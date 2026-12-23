import { useQuery, useQueryClient } from "@tanstack/react-query";
import { UserRoundCog } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { useForm } from "react-hook-form";
import { driverQueryKeys, getAssignableDrivers } from "../api/drivers";
import { assignVehicleDriver, getVehicle, vehicleQueryKeys, type Vehicle } from "../api/vehicles";
import { isUnauthorized } from "../api/requestFailure";
import { usePopUps } from "../context/PopUpContextDefinition";
import { replaceVehicleRows } from "../utils/vehicleCache";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";
import { EmptyValue } from "./ExpiryDate";

/** The chosen driver's identifier as the select's value; empty for `— Bez vozača —`. */
type AssignForm = { driverId: string };

type DriverOption = { id: number | string; firstName: string; lastName: string };

const pickerHint = "Prikazani su samo aktivni vozači koji nisu dodeljeni drugom vozilu.";
const genericFailureMessage = "Vozač vozila nije sačuvan. Pokušajte ponovo.";
const loadFailureMessage = "Podaci vozila trenutno nisu dostupni.";
const pickerFailureMessage = "Lista vozača trenutno nije dostupna.";

function toForm(vehicle: Vehicle): AssignForm {
  return { driverId: vehicle.currentDriver ? String(vehicle.currentDriver.id) : "" };
}

function driverName(driver: DriverOption) {
  return `${driver.lastName} ${driver.firstName}`;
}

/**
 * Assigns a driver to a vehicle or removes its driver. The dialog opens directly from the list row,
 * with its version; the picker offers the drivers without a vehicle plus the vehicle's own driver.
 * A driver who reached another vehicle after the picker loaded is refused, and the picker reloads.
 */
export function AssignVehicleDriverDialog({ vehicle, onClose }: { vehicle: Vehicle; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  // An unknown outcome may have changed the driver list's `Vozilo` column too.
  const outcome = useVehicleDriverWriteOutcome({
    record: "vehicle",
    staleQueryKeys: [vehicleQueryKeys.all, driverQueryKeys.all],
  });
  // The vehicle the choice was last set from: its version is the one the save sends.
  const [loaded, setLoaded] = useState(vehicle);
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const cancelButton = useRef<HTMLButtonElement>(null);
  const vehicleId = Number(vehicle.id);
  const assignable = useQuery({
    queryKey: driverQueryKeys.assignable(vehicleId),
    queryFn: () => getAssignableDrivers(vehicleId),
    retry: false,
    // The list stays as loaded while the dialog is open: a reload in the background could drop the
    // chosen driver. The server refuses a driver taken meanwhile, and the picker then reloads.
    refetchOnWindowFocus: false,
  });
  const {
    register,
    handleSubmit,
    setFocus,
    reset,
    getValues,
    setValue,
    formState: { isSubmitting },
  } = useForm<AssignForm>({ defaultValues: toForm(vehicle) });

  // The picker is disabled while it loads, so the dialog opens with focus on `Otkaži`; once the
  // list is there, focus moves to the picker, unless the user has already moved it.
  const pickerReady = assignable.isSuccess;
  useEffect(() => {
    if (pickerReady && document.activeElement === cancelButton.current) {
      setFocus("driverId");
    }
  }, [pickerReady, setFocus]);

  // The vehicle's own driver is always offered, so the current choice can always be shown: before
  // the list arrives, and while a reload after a 409 has not yet brought the newer driver.
  const own = loaded.currentDriver;
  const listed: DriverOption[] = assignable.data ?? [];
  const drivers: DriverOption[] =
    own && !listed.some((driver) => String(driver.id) === String(own.id)) ? [own, ...listed] : listed;
  const offeredIds = drivers.map((driver) => String(driver.id)).join(",");

  // Whenever the offered drivers change, the shown choice and the value the save sends stay the
  // same: a choice that is no longer offered falls back to the vehicle's own driver.
  useEffect(() => {
    const chosen = getValues("driverId");
    const offered = chosen === "" || offeredIds.split(",").includes(chosen);
    setValue("driverId", offered ? chosen : toForm(loaded).driverId);
  }, [offeredIds, loaded, getValues, setValue]);

  /** Reloads the picker after a refusal that may come from a changed list. */
  async function reloadPicker() {
    const result = await assignable.refetch();
    if (result.isError && !isUnauthorized(result.error)) {
      setFormMessages((shown) => [...new Set([...shown, pickerFailureMessage])]);
    }
  }

  const onSubmit = async ({ driverId }: AssignForm) => {
    setFormMessages([]);
    try {
      const updated = await assignVehicleDriver(Number(loaded.id), {
        driverId: driverId === "" ? null : Number(driverId),
        version: loaded.version,
      });
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceVehicleRows(queryClient, updated);
      onClose();
      // The same version means the choice equalled the current driver: nothing changed, so no
      // pop-up and no stale driver list (docs/DESIGN.md, "Success pop-ups").
      if (Number(updated.version) !== Number(loaded.version)) {
        void queryClient.invalidateQueries({ queryKey: driverQueryKeys.all, refetchType: "none" });
        popUps.show(
          updated.currentDriver
            ? `Vozač vozila ${updated.plate} je promenjen.`
            : `Vozač je uklonjen sa vozila ${updated.plate}.`,
        );
      }
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          form.push(genericFailureMessage);
          break;
        case "rejection":
          form.push(failure.message);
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
        // the vehicle's own driver before the reload, so a failed reload cannot leave the refused
        // driver chosen in a disabled picker. Not to `— Bez vozača —`: saving that removes the driver.
        setValue("driverId", toForm(loaded).driverId);
        await reloadPicker();
      } else if (failure.kind === "rejection" && failure.code === "VEHICLE_VERSION_CONFLICT") {
        // The dialog shows the vehicle's newer driver with its version; the user chooses again.
        let current: Vehicle;
        try {
          current = await getVehicle(Number(loaded.id));
        } catch (reloadError: unknown) {
          if (!isUnauthorized(reloadError)) {
            setFormMessages((shown) => [...new Set([...shown, loadFailureMessage])]);
          }
          return;
        }
        setLoaded(current);
        reset(toForm(current));
        replaceVehicleRows(queryClient, current);
        // The vehicle's own driver may have changed, and the picker always offers it.
        await reloadPicker();
      }
    }
  };

  const close = isSubmitting ? undefined : onClose;

  return (
    <Dialog title="Dodela vozača" icon={UserRoundCog} tone="info" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <p className="field-hint">Registarska oznaka: <strong>{loaded.plate}</strong></p>
        <p className="field-hint">Trenutni vozač: {own ? <strong>{driverName(own)}</strong> : <EmptyValue text="nema" />}</p>

        <label htmlFor="assign-vehicle-driver">Vozač</label>
        <select
          id="assign-vehicle-driver"
          aria-describedby="assign-vehicle-driver-hint"
          disabled={!assignable.isSuccess}
          {...register("driverId")}
        >
          <option value="">— Bez vozača —</option>
          {drivers.map((driver) => (
            <option key={driver.id} value={String(driver.id)}>{driverName(driver)}</option>
          ))}
        </select>
        <p id="assign-vehicle-driver-hint" className="field-hint">{pickerHint}</p>
        {assignable.isPending && <p className="field-hint">Učitavanje vozača...</p>}
        {assignable.isError && !isUnauthorized(assignable.error) && !formMessages.includes(pickerFailureMessage) && (
          <p className="alert" role="alert">{pickerFailureMessage}</p>
        )}

        {formMessages.length > 0 && (
          <div className="alert" role="alert">
            {formMessages.map((message) => <p key={message}>{message}</p>)}
          </div>
        )}

        <div className="dialog-actions">
          <button ref={cancelButton} type="button" className="secondary" disabled={isSubmitting} onClick={onClose}>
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
