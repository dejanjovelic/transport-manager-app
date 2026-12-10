import { useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useRef, useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { isUnauthorized } from "../api/requestFailure";
import { updateUserProfile, userQueryKeys, type User } from "../api/users";
import { usePopUps } from "../context/PopUpContextDefinition";
import { fetchUserFresh, replaceUserRows } from "../utils/userCache";
import { useUserWriteOutcome } from "../utils/useUserWriteOutcome";
import { firstNameMessage, lastNameMessage, notBlank } from "../utils/userForm";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

type ProfileForm = {
  firstName: string;
  lastName: string;
  email: string;
  phoneNumber: string;
};

const fieldNames: FieldPath<ProfileForm>[] = ["firstName", "lastName", "email", "phoneNumber"];

const genericFailureMessage = "Podaci korisnika nisu sačuvani. Pokušajte ponovo.";
const loadFailureMessage = "Podaci korisnika trenutno nisu dostupni.";

function toForm(user: User): ProfileForm {
  return {
    firstName: user.firstName,
    lastName: user.lastName,
    email: user.email ?? "",
    phoneNumber: user.phoneNumber ?? "",
  };
}

type LoadState = "loading" | "loaded" | "failed";

/**
 * Edits an account's first name, last name, email, and phone. Every open reads the account
 * again, so the save always sends the version the server has now, not a cached one.
 */
export function EditUserProfileDialog({ userId, onClose }: { userId: string; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useUserWriteOutcome({
    issuesTemporaryPassword: false,
    staleQueryKeys: [userQueryKeys.list, userQueryKeys.detail(userId)],
  });
  const [loadState, setLoadState] = useState<LoadState>("loading");
  const [loaded, setLoaded] = useState<User | null>(null);
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const focusedAfterLoad = useRef(false);
  const {
    register,
    handleSubmit,
    setError,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<ProfileForm>({
    defaultValues: { firstName: "", lastName: "", email: "", phoneNumber: "" },
  });

  const updateRows = useCallback((user: User) => replaceUserRows(queryClient, user), [queryClient]);

  const fetchFresh = useCallback(() => fetchUserFresh(queryClient, userId), [queryClient, userId]);

  const applyLoaded = useCallback(
    (user: User) => {
      setLoaded(user);
      reset(toForm(user));
      updateRows(user);
      setLoadState("loaded");
    },
    [reset, updateRows],
  );

  useEffect(() => {
    let active = true;
    fetchFresh().then(
      (user) => {
        if (active) {
          applyLoaded(user);
        }
      },
      (error: unknown) => {
        // A 401 is a confirmed session loss and is handled centrally.
        if (active && !isUnauthorized(error)) {
          setLoadState("failed");
        }
      },
    );
    return () => {
      active = false;
    };
  }, [fetchFresh, applyLoaded]);

  // The form appears only after the first read, when the panel already holds focus itself;
  // focus then moves to the first field, once. The panel may still be sliding in, so the move
  // must not scroll it into view (react-hook-form's setFocus cannot pass that option).
  useEffect(() => {
    if (loaded !== null && !focusedAfterLoad.current) {
      focusedAfterLoad.current = true;
      document.getElementById("edit-first-name")?.focus({ preventScroll: true });
    }
  }, [loaded]);

  const retryRead = () => {
    setLoadState("loading");
    fetchFresh().then(applyLoaded, (error: unknown) => {
      if (!isUnauthorized(error)) {
        setLoadState("failed");
      }
    });
  };

  const onSubmit = async (values: ProfileForm) => {
    if (!loaded) {
      return;
    }
    setFormMessages([]);
    try {
      const user = await updateUserProfile(userId, { ...values, concurrencyStamp: loaded.concurrencyStamp });
      outcome.succeeded();
      queryClient.setQueryData(userQueryKeys.detail(userId), user);
      updateRows(user);
      onClose();
      // Also after a save that changed nothing: the data is saved as shown.
      popUps.show(`Podaci korisnika ${user.username} su sačuvani.`);
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if ((fieldNames as string[]).includes(key)) {
              setError(key as FieldPath<ProfileForm>, { type: "server", message: fieldErrors.join(" ") });
            } else {
              form.push(genericFailureMessage);
            }
          }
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
      if (failure.kind === "rejection" && failure.code === "USER_VERSION_CONFLICT") {
        // The form shows the newer state with its version; the administrator repeats the change.
        try {
          applyLoaded(await fetchFresh());
        } catch (reloadError: unknown) {
          if (!isUnauthorized(reloadError)) {
            setFormMessages((current) => [...new Set([...current, loadFailureMessage])]);
          }
        }
      }
    }
  };

  const close = isSubmitting ? undefined : onClose;

  return (
    <Dialog title="Izmena podataka korisnika" variant="panel" onEscape={close} className="user-dialog">
      {loadState === "loading" && loaded === null && <p>Učitavanje podataka korisnika...</p>}
      {loadState === "failed" && loaded === null && (
        <>
          <p className="alert" role="alert">{loadFailureMessage}</p>
          <div className="dialog-actions">
            <button type="button" className="secondary" onClick={onClose}>Otkaži</button>
            <button type="button" onClick={retryRead}>Pokušaj ponovo</button>
          </div>
        </>
      )}
      {loaded !== null && (
        <form onSubmit={handleSubmit(onSubmit)} noValidate>
          <p className="field-hint">Korisničko ime: <strong>{loaded.username}</strong></p>

          <label htmlFor="edit-first-name">Ime</label>
          <input
            id="edit-first-name"
            autoComplete="off"
            aria-invalid={Boolean(errors.firstName)}
            {...register("firstName", { validate: notBlank(firstNameMessage) })}
          />
          {errors.firstName && <p className="field-error">{errors.firstName.message}</p>}

          <label htmlFor="edit-last-name">Prezime</label>
          <input
            id="edit-last-name"
            autoComplete="off"
            aria-invalid={Boolean(errors.lastName)}
            {...register("lastName", { validate: notBlank(lastNameMessage) })}
          />
          {errors.lastName && <p className="field-error">{errors.lastName.message}</p>}

          <label htmlFor="edit-email">E-pošta</label>
          <input
            id="edit-email"
            type="email"
            autoComplete="off"
            aria-invalid={Boolean(errors.email)}
            {...register("email")}
          />
          {errors.email && <p className="field-error">{errors.email.message}</p>}

          <label htmlFor="edit-phone">Broj telefona</label>
          <input
            id="edit-phone"
            type="tel"
            autoComplete="off"
            aria-invalid={Boolean(errors.phoneNumber)}
            {...register("phoneNumber")}
          />
          {errors.phoneNumber && <p className="field-error">{errors.phoneNumber.message}</p>}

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
      )}
    </Dialog>
  );
}
