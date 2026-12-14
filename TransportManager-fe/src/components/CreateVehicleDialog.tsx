import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { createVehicle, vehicleQueryKeys } from "../api/vehicles";
import { usePopUps } from "../context/PopUpContextDefinition";
import { atMost, normalizeWhitespace, notBlank } from "../utils/userForm";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import {
  consumptionNormMessage,
  emptyVehicleForm,
  isValidPlate,
  makeMessage,
  makeModelMaxLength,
  modelMessage,
  parseConsumptionNorm,
  parseStartingMileage,
  plateMessage,
  startingMileageMessage,
  toCreateVehicleRequest,
  vehicleFieldNames,
  type VehicleForm,
} from "../utils/vehicleForm";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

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
        <label htmlFor="create-vehicle-plate">Registarska oznaka</label>
        <input
          id="create-vehicle-plate"
          autoComplete="off"
          aria-invalid={Boolean(errors.plate)}
          {...register("plate", {
            validate: {
              required: notBlank(plateMessage),
              format: (value) => isValidPlate(value) || plateMessage,
            },
          })}
        />
        {errors.plate && <p className="field-error">{errors.plate.message}</p>}

        <label htmlFor="create-vehicle-make">Marka</label>
        <input
          id="create-vehicle-make"
          autoComplete="off"
          aria-invalid={Boolean(errors.make)}
          {...register("make", {
            validate: {
              required: notBlank(makeMessage),
              length: atMost(makeModelMaxLength, normalizeWhitespace, makeMessage),
            },
          })}
        />
        {errors.make && <p className="field-error">{errors.make.message}</p>}

        <label htmlFor="create-vehicle-model">Model</label>
        <input
          id="create-vehicle-model"
          autoComplete="off"
          aria-invalid={Boolean(errors.model)}
          {...register("model", {
            validate: {
              required: notBlank(modelMessage),
              length: atMost(makeModelMaxLength, normalizeWhitespace, modelMessage),
            },
          })}
        />
        {errors.model && <p className="field-error">{errors.model.message}</p>}

        {/* Text with a number keypad, not type="number", so that 125.000 is never read as 125. */}
        <label htmlFor="create-vehicle-starting-mileage">Početna kilometraža (km)</label>
        <input
          id="create-vehicle-starting-mileage"
          inputMode="numeric"
          autoComplete="off"
          aria-invalid={Boolean(errors.startingMileage)}
          {...register("startingMileage", {
            validate: (value) => parseStartingMileage(value) !== null || startingMileageMessage,
          })}
        />
        {errors.startingMileage && <p className="field-error">{errors.startingMileage.message}</p>}

        <label htmlFor="create-vehicle-consumption-norm">Normativ potrošnje (l/100 km)</label>
        <input
          id="create-vehicle-consumption-norm"
          inputMode="decimal"
          autoComplete="off"
          aria-invalid={Boolean(errors.consumptionNorm)}
          {...register("consumptionNorm", {
            validate: (value) => parseConsumptionNorm(value) !== undefined || consumptionNormMessage,
          })}
        />
        {errors.consumptionNorm && <p className="field-error">{errors.consumptionNorm.message}</p>}

        <label htmlFor="create-vehicle-registration">Registracija ističe</label>
        <input id="create-vehicle-registration" type="date" {...register("registrationExpiresOn")} />

        <label htmlFor="create-vehicle-inspection">Tehnički pregled</label>
        <input id="create-vehicle-inspection" type="date" {...register("nextInspectionOn")} />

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
