import { useQueryClient, type QueryKey } from "@tanstack/react-query";
import { useRef } from "react";
import { rememberedOutcomeHints, unknownOutcomeMessages } from "./userWriteFailure";
import { classifyWriteFailure, type WriteFailure } from "./writeFailure";

export interface UserWriteOutcomeOptions {
  /** Whether a successful save issues a temporary password (create, reactivate, reset). */
  issuesTemporaryPassword: boolean;
  /** Queries whose data an unknown outcome may have made stale. */
  staleQueryKeys: QueryKey[];
}

export interface HandledUserWriteFailure {
  failure: WriteFailure;
  /** Form-level messages: the busy or unknown-outcome text, or the remembered-outcome hint. */
  formMessages: string[];
}

/**
 * The shared failure handling of a user-management dialog. It remembers an unknown outcome
 * until a save from the dialog succeeds; the dialog unmounts on close, which forgets it too.
 * Nothing is ever resent automatically.
 */
export function useUserWriteOutcome({ issuesTemporaryPassword, staleQueryKeys }: UserWriteOutcomeOptions) {
  const queryClient = useQueryClient();
  const unknownOutcomeRemembered = useRef(false);

  function succeeded() {
    unknownOutcomeRemembered.current = false;
  }

  function failed(error: unknown): HandledUserWriteFailure {
    const failure = classifyWriteFailure(error);
    switch (failure.kind) {
      case "databaseBusy":
        return { failure, formMessages: [failure.message] };
      case "unknownOutcome":
        unknownOutcomeRemembered.current = true;
        // Marked stale only: the next read shows the true state, and no request is resent.
        for (const queryKey of staleQueryKeys) {
          void queryClient.invalidateQueries({ queryKey, refetchType: "none" });
        }
        return { failure, formMessages: unknownOutcomeMessages(issuesTemporaryPassword) };
      case "rejection":
        return {
          failure,
          formMessages: rememberedOutcomeHints(
            failure.code,
            unknownOutcomeRemembered.current,
            issuesTemporaryPassword,
          ),
        };
      default:
        return { failure, formMessages: [] };
    }
  }

  return { succeeded, failed };
}
