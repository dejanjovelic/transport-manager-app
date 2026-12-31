import { useQueryClient, type QueryKey } from "@tanstack/react-query";
import { useRef } from "react";
import {
  vehicleDriverRememberedOutcomeHint,
  vehicleDriverUnknownOutcomeMessages,
  type VehicleDriverRecord,
} from "./vehicleDriverWriteFailure";
import { classifyWriteFailure, type WriteFailure } from "./writeFailure";

export interface VehicleDriverWriteOutcomeOptions {
  /** Chooses the vehicle, driver, client, or city wording. */
  record: VehicleDriverRecord;
  /** Queries whose data an unknown outcome may have made stale. */
  staleQueryKeys: QueryKey[];
}

export interface HandledVehicleDriverWriteFailure {
  failure: WriteFailure;
  /** Form-level messages: the busy or unknown-outcome text, or the remembered-outcome hint. */
  formMessages: string[];
}

/**
 * The shared failure handling of the vehicle, driver, client, and city dialogs and side panels. It
 * remembers an unknown outcome until a save from the dialog succeeds; the dialog unmounts on close, which
 * forgets it too. Nothing is ever resent automatically.
 */
export function useVehicleDriverWriteOutcome({ record, staleQueryKeys }: VehicleDriverWriteOutcomeOptions) {
  const queryClient = useQueryClient();
  const unknownOutcomeRemembered = useRef(false);

  function succeeded() {
    unknownOutcomeRemembered.current = false;
  }

  function failed(error: unknown): HandledVehicleDriverWriteFailure {
    const failure = classifyWriteFailure(error);
    switch (failure.kind) {
      case "databaseBusy":
        // Nothing was saved; the input stays and the user may save again by hand.
        return { failure, formMessages: [failure.message] };
      case "unknownOutcome":
        unknownOutcomeRemembered.current = true;
        // Marked stale only: the next read shows the true state, and no request is resent.
        for (const queryKey of staleQueryKeys) {
          void queryClient.invalidateQueries({ queryKey, refetchType: "none" });
        }
        return { failure, formMessages: [vehicleDriverUnknownOutcomeMessages[record]] };
      case "rejection":
        return {
          failure,
          formMessages: vehicleDriverRememberedOutcomeHint(record, failure.code, unknownOutcomeRemembered.current),
        };
      default:
        return { failure, formMessages: [] };
    }
  }

  return { succeeded, failed };
}
