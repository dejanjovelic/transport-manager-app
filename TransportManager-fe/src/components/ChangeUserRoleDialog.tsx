import { Shield } from "lucide-react";
import { useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useRef, useState } from "react";
import { useForm } from "react-hook-form";
import { isUnauthorized } from "../api/requestFailure";
import { changeUserRole, userQueryKeys, type User, type UserRoleFilter } from "../api/users";
import { usePopUps } from "../context/PopUpContextDefinition";
import { fetchUserFresh, replaceUserRows } from "../utils/userCache";
import { notBlank, roleMessage } from "../utils/userForm";
import { useUserWriteOutcome } from "../utils/useUserWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

type RoleForm = { role: UserRoleFilter | "" };

const genericFailureMessage = "Uloga korisnika nije sačuvana. Pokušajte ponovo.";
const loadFailureMessage = "Podaci korisnika trenutno nisu dostupni.";

/** The account's single role, or none to choose when it has no role or several (`Neispravna uloga`). */
function toForm(user: User, roleLabels: Record<UserRoleFilter, string>): RoleForm {
  return { role: user.role !== null && user.role in roleLabels ? (user.role as UserRoleFilter) : "" };
}

type LoadState = "loading" | "loaded" | "failed";

/**
 * Gives an account exactly one role. Every open reads the account again, so the save always
 * sends the version the server has now, not a cached one.
 */
export function ChangeUserRoleDialog({
  userId,
  roleLabels,
  onClose,
}: {
  userId: string;
  roleLabels: Record<UserRoleFilter, string>;
  onClose: () => void;
}) {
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
    setFocus,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<RoleForm>({ defaultValues: { role: "" } });

  const fetchFresh = useCallback(() => fetchUserFresh(queryClient, userId), [queryClient, userId]);

  const applyLoaded = useCallback(
    (user: User) => {
      setLoaded(user);
      reset(toForm(user, roleLabels));
      replaceUserRows(queryClient, user);
      setLoadState("loaded");
    },
    [queryClient, reset, roleLabels],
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

  // The form appears only after the first read, when the dialog already holds focus itself;
  // focus then moves to the role choice, once.
  useEffect(() => {
    if (loaded !== null && !focusedAfterLoad.current) {
      focusedAfterLoad.current = true;
      setFocus("role");
    }
  }, [loaded, setFocus]);

  const retryRead = () => {
    setLoadState("loading");
    fetchFresh().then(applyLoaded, (error: unknown) => {
      if (!isUnauthorized(error)) {
        setLoadState("failed");
      }
    });
  };

  const onSubmit = async ({ role }: RoleForm) => {
    if (!loaded || role === "") {
      return;
    }
    setFormMessages([]);
    try {
      const user = await changeUserRole(userId, { role, concurrencyStamp: loaded.concurrencyStamp });
      outcome.succeeded();
      queryClient.setQueryData(userQueryKeys.detail(userId), user);
      replaceUserRows(queryClient, user);
      onClose();
      // Saving the role the account already has is a no-op that keeps the version; saying the
      // role was changed would be untrue (docs/DESIGN.md, "Success pop-ups").
      if (user.concurrencyStamp !== loaded.concurrencyStamp) {
        popUps.show(`Uloga korisnika ${user.username} je promenjena.`);
      }
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if (key === "role") {
              setError("role", { type: "server", message: fieldErrors.join(" ") });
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
        // The dialog shows the newer role with its version; the administrator chooses again.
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
  const currentRole =
    loaded === null
      ? null
      : loaded.role !== null && loaded.role in roleLabels
        ? roleLabels[loaded.role as UserRoleFilter]
        : "Neispravna uloga";

  return (
    <Dialog title="Promena uloge korisnika" icon={Shield} tone="info" onEscape={close} className="user-dialog">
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
          <p className="field-hint">Trenutna uloga: <strong>{currentRole}</strong></p>

          <label htmlFor="change-role">Uloga</label>
          <select
            id="change-role"
            aria-invalid={Boolean(errors.role)}
            aria-describedby="change-role-hint"
            {...register("role", { validate: notBlank(roleMessage) })}
          >
            <option value="">Izaberite ulogu</option>
            {(Object.keys(roleLabels) as UserRoleFilter[]).map((role) => (
              <option key={role} value={role}>{roleLabels[role]}</option>
            ))}
          </select>
          {errors.role && <p className="field-error">{errors.role.message}</p>}
          <p className="field-hint" id="change-role-hint">
            Promena uloge završava sve sesije ovog korisnika; korisnik će morati ponovo da se prijavi.
          </p>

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
