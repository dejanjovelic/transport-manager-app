import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { driverQueryKeys, getAssignableDrivers } from "../api/drivers";
import { isUnauthorized } from "../api/requestFailure";
import { createVehicle, vehicleQueryKeys } from "../api/vehicles";
import { usePopUps } from "../context/PopUpContextDefinition";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { emptyVehicleForm, toCreateVehicleRequest, vehicleFieldNames, type VehicleForm } from "../utils/vehicleForm";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";
import { VehicleFormFields } from "./VehicleFormFields";

const genericFailureMessage = "Vozilo nije sačuvano. Pokušajte ponovo.";
const pickerHint = "Prikazani su samo aktivni vozači koji nisu dodeljeni drugom vozilu.";
const pickerFailureMessage = "Lista vozača trenutno nije dostupna.";

export function CreateVehicleDialog({ onClose }: { onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  // An unknown outcome may have given a driver a vehicle, which the driver list shows too.
  const outcome = useVehicleDriverWriteOutcome({
    record: "vehicle",
    staleQueryKeys: [vehicleQueryKeys.all, driverQueryKeys.all],
  });
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const unassigned = useQuery({
    queryKey: driverQueryKeys.unassigned,
    queryFn: () => getAssignableDrivers(),
    retry: false,
    // The list stays as loaded while the panel is open: a reload in the background could drop the
    // chosen driver. The server refuses a driver taken meanwhile, and the picker then reloads.
    refetchOnWindowFocus: false,
  });
  const {
    register,
    control,
    handleSubmit,
    setError,
    setValue,
    formState: { errors, isSubmitting },
  } = useForm<VehicleForm>({ defaultValues: { ...emptyVehicleForm, driverId: "" } });

  const drivers = unassigned.data ?? [];

  /** Reloads the picker after a refusal that comes from a changed list. */
  async function reloadPicker() {
    const result = await unassigned.refetch();
    if (result.isError && !isUnauthorized(result.error)) {
      setFormMessages((shown) => [...new Set([...shown, pickerFailureMessage])]);
    }
  }

  const onSubmit = async (values: VehicleForm) => {
    setFormMessages([]);
    try {
      const created = await createVehicle({
        ...toCreateVehicleRequest(values),
        driverId: values.driverId ? Number(values.driverId) : null,
      });
      outcome.succeeded();
      // The list is read again, so the new vehicle appears in its sorted position.
      void queryClient.invalidateQueries({ queryKey: vehicleQueryKeys.list });
      if (created.currentDriver) {
        // The driver list's `Vozilo` column changed; it is read again when shown.
        void queryClient.invalidateQueries({ queryKey: driverQueryKeys.all, refetchType: "none" });
      }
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
      if (failure.kind === "rejection" && (failure.code === "DRIVER_ALREADY_ASSIGNED" || failure.code === "DRIVER_INACTIVE")) {
        // Someone gave the driver another vehicle or deactivated them after the picker loaded
        // (docs/DESIGN.md, "Driver picker"). The choice goes back to
        // no driver before the reload, so a failed reload cannot leave the refused driver chosen
        // in a disabled picker.
        setValue("driverId", "");
        await reloadPicker();
      }
    }
  };

  const close = isSubmitting ? undefined : onClose;

  return (
    <Dialog title="Novo vozilo" variant="panel" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <VehicleFormFields idPrefix="create-vehicle" register={register} control={control} errors={errors} />

        <label htmlFor="create-vehicle-driver">Vozač</label>
        <select
          id="create-vehicle-driver"
          aria-describedby="create-vehicle-driver-hint"
          disabled={!unassigned.isSuccess}
          {...register("driverId")}
        >
          <option value="">— Bez vozača —</option>
          {drivers.map((driver) => (
            <option key={driver.id} value={String(driver.id)}>{`${driver.lastName} ${driver.firstName}`}</option>
          ))}
        </select>
        <p id="create-vehicle-driver-hint" className="field-hint">{pickerHint}</p>
        {unassigned.isPending && <p className="field-hint">Učitavanje vozača...</p>}
        {unassigned.isError && !isUnauthorized(unassigned.error) && !formMessages.includes(pickerFailureMessage) && (
          <p className="alert" role="alert">{pickerFailureMessage}</p>
        )}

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
