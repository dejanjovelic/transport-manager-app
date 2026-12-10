import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import {
  createUser,
  userQueryKeys,
  type CreateUserRequest,
  type UserRoleFilter,
} from "../api/users";
import { useTemporaryPassword } from "../context/TemporaryPasswordContextDefinition";
import { useUserWriteOutcome } from "../utils/useUserWriteOutcome";
import { firstNameMessage, lastNameMessage, notBlank, roleMessage } from "../utils/userForm";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

type CreateUserForm = {
  username: string;
  firstName: string;
  lastName: string;
  email: string;
  phoneNumber: string;
  role: UserRoleFilter | "";
};

const fieldNames: FieldPath<CreateUserForm>[] = [
  "username",
  "firstName",
  "lastName",
  "email",
  "phoneNumber",
  "role",
];

// The server's messages (docs/DESIGN.md); the client checks only that required fields are filled.
const requiredMessages = {
  username:
    "Korisničko ime mora imati od 3 do 50 karaktera i može sadržati samo slova a-z i A-Z, cifre i znakove - . _ @ +.",
  firstName: firstNameMessage,
  lastName: lastNameMessage,
  role: roleMessage,
};

const genericFailureMessage = "Korisnik nije sačuvan. Pokušajte ponovo.";

export function CreateUserDialog({
  roleLabels,
  onClose,
}: {
  roleLabels: Record<UserRoleFilter, string>;
  onClose: () => void;
}) {
  const queryClient = useQueryClient();
  const { show: showTemporaryPassword } = useTemporaryPassword();
  const outcome = useUserWriteOutcome({
    issuesTemporaryPassword: true,
    staleQueryKeys: [userQueryKeys.list],
  });
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<CreateUserForm>({
    defaultValues: { username: "", firstName: "", lastName: "", email: "", phoneNumber: "", role: "" },
  });

  const onSubmit = async (values: CreateUserForm) => {
    setFormMessages([]);
    try {
      const created = await createUser(values as CreateUserRequest);
      outcome.succeeded();
      // Only the account is cached; the password goes to the one-time dialog alone.
      queryClient.setQueryData(userQueryKeys.detail(created.user.id), created.user);
      void queryClient.invalidateQueries({ queryKey: userQueryKeys.list });
      showTemporaryPassword({ username: created.user.username, temporaryPassword: created.temporaryPassword });
      onClose();
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if ((fieldNames as string[]).includes(key)) {
              setError(key as FieldPath<CreateUserForm>, { type: "server", message: fieldErrors.join(" ") });
            } else {
              form.push(genericFailureMessage);
            }
          }
          break;
        case "rejection":
          if (failure.code === "USERNAME_TAKEN") {
            setError("username", { type: "server", message: failure.message });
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

  // Closing while a save is in flight could lose the only copy of the temporary password.
  const close = isSubmitting ? undefined : onClose;

  return (
    <Dialog title="Novi korisnik" variant="panel" onEscape={close} className="user-dialog">
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <label htmlFor="create-username">Korisničko ime</label>
        <p className="field-hint" id="create-username-hint">
          Dozvoljeni znakovi: slova a-z i A-Z, cifre i znakovi - . _ @ +. Od 3 do 50 karaktera.
        </p>
        <input
          id="create-username"
          autoComplete="off"
          aria-describedby="create-username-hint"
          aria-invalid={Boolean(errors.username)}
          {...register("username", { validate: notBlank(requiredMessages.username) })}
        />
        {errors.username && <p className="field-error">{errors.username.message}</p>}

        <label htmlFor="create-first-name">Ime</label>
        <input
          id="create-first-name"
          autoComplete="off"
          aria-invalid={Boolean(errors.firstName)}
          {...register("firstName", { validate: notBlank(requiredMessages.firstName) })}
        />
        {errors.firstName && <p className="field-error">{errors.firstName.message}</p>}

        <label htmlFor="create-last-name">Prezime</label>
        <input
          id="create-last-name"
          autoComplete="off"
          aria-invalid={Boolean(errors.lastName)}
          {...register("lastName", { validate: notBlank(requiredMessages.lastName) })}
        />
        {errors.lastName && <p className="field-error">{errors.lastName.message}</p>}

        <label htmlFor="create-email">E-pošta</label>
        <input
          id="create-email"
          type="email"
          autoComplete="off"
          aria-invalid={Boolean(errors.email)}
          {...register("email")}
        />
        {errors.email && <p className="field-error">{errors.email.message}</p>}

        <label htmlFor="create-phone">Broj telefona</label>
        <input
          id="create-phone"
          type="tel"
          autoComplete="off"
          aria-invalid={Boolean(errors.phoneNumber)}
          {...register("phoneNumber")}
        />
        {errors.phoneNumber && <p className="field-error">{errors.phoneNumber.message}</p>}

        <label htmlFor="create-role">Uloga</label>
        <select
          id="create-role"
          aria-invalid={Boolean(errors.role)}
          {...register("role", { validate: notBlank(requiredMessages.role) })}
        >
          <option value="">Izaberite ulogu</option>
          {(Object.keys(roleLabels) as UserRoleFilter[]).map((role) => (
            <option key={role} value={role}>{roleLabels[role]}</option>
          ))}
        </select>
        {errors.role && <p className="field-error">{errors.role.message}</p>}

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
