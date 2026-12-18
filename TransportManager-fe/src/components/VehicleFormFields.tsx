import type { Control, FieldErrors, UseFormRegister } from "react-hook-form";
import { atMost, normalizeWhitespace, notBlank } from "../utils/userForm";
import {
  consumptionNormMessage,
  isValidPlate,
  makeMessage,
  makeModelMaxLength,
  modelMessage,
  parseConsumptionNorm,
  parseStartingMileage,
  plateMessage,
  startingMileageMessage,
  type VehicleForm,
} from "../utils/vehicleForm";
import { DateField } from "./DateField";

/**
 * The seven vehicle fields with their labels, checks, and field errors. `idPrefix` keeps the ids
 * of the create and the edit form apart. The dates are shared date fields, which need `control`.
 */
export function VehicleFormFields({
  idPrefix,
  register,
  control,
  errors,
}: {
  idPrefix: string;
  register: UseFormRegister<VehicleForm>;
  control: Control<VehicleForm>;
  errors: FieldErrors<VehicleForm>;
}) {
  return (
    <>
      <label htmlFor={`${idPrefix}-plate`}>Registarska oznaka</label>
      <input
        id={`${idPrefix}-plate`}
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

      <label htmlFor={`${idPrefix}-make`}>Marka</label>
      <input
        id={`${idPrefix}-make`}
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

      <label htmlFor={`${idPrefix}-model`}>Model</label>
      <input
        id={`${idPrefix}-model`}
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
      <label htmlFor={`${idPrefix}-starting-mileage`}>Početna kilometraža (km)</label>
      <input
        id={`${idPrefix}-starting-mileage`}
        inputMode="numeric"
        autoComplete="off"
        aria-invalid={Boolean(errors.startingMileage)}
        {...register("startingMileage", {
          validate: (value) => parseStartingMileage(value) !== null || startingMileageMessage,
        })}
      />
      {errors.startingMileage && <p className="field-error">{errors.startingMileage.message}</p>}

      <label htmlFor={`${idPrefix}-consumption-norm`}>Normativ potrošnje (l/100 km)</label>
      <input
        id={`${idPrefix}-consumption-norm`}
        inputMode="decimal"
        autoComplete="off"
        aria-invalid={Boolean(errors.consumptionNorm)}
        {...register("consumptionNorm", {
          validate: (value) => parseConsumptionNorm(value) !== undefined || consumptionNormMessage,
        })}
      />
      {errors.consumptionNorm && <p className="field-error">{errors.consumptionNorm.message}</p>}

      <DateField
        id={`${idPrefix}-registration`}
        label="Registracija ističe"
        name="registrationExpiresOn"
        control={control}
      />

      <DateField id={`${idPrefix}-inspection`} label="Tehnički pregled" name="nextInspectionOn" control={control} />
    </>
  );
}
