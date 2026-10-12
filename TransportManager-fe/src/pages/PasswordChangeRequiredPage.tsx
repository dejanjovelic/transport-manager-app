import axios from "axios";
import { startTransition, useState } from "react";
import { useForm } from "react-hook-form";
import { useNavigate } from "react-router-dom";
import {
  replaceTemporaryPassword,
  type ApiError,
  type MandatoryPasswordChangeRequest,
} from "../api/authentication";
import { SignOutButton } from "../components/SignOutButton";
import { useAuth } from "../context/AuthContextDefinition";

const policyMessage =
  "Lozinka mora imati najmanje 8 karaktera, najmanje jedno veliko slovo, jedno malo slovo, jednu cifru i jedan specijalni karakter.";

function satisfiesPasswordPolicy(value: string) {
  return value.length >= 8
    && /\p{Lu}/u.test(value)
    && /\p{Ll}/u.test(value)
    && /[0-9]/.test(value)
    && /[^\p{L}\p{N}]/u.test(value);
}

export function PasswordChangeRequiredPage() {
  const { session, clearRevokedSession } = useAuth();
  const navigate = useNavigate();
  const [submitError, setSubmitError] = useState<string | null>(null);
  const {
    register,
    handleSubmit,
    getValues,
    formState: { errors, isSubmitting },
  } = useForm<MandatoryPasswordChangeRequest>();

  const onSubmit = async (values: MandatoryPasswordChangeRequest) => {
    setSubmitError(null);
    try {
      await replaceTemporaryPassword(values);
      // The server revoked every session. Router navigation runs as a transition,
      // so the session is cleared in the same transition; otherwise the restricted
      // route would redirect first and drop the success notice.
      startTransition(() => {
        navigate("/login", { replace: true, state: { passwordChanged: true } });
        clearRevokedSession();
      });
    } catch (error: unknown) {
      if (
        axios.isAxiosError<ApiError>(error)
        && error.response?.status === 400
        && error.response.data?.message
      ) {
        setSubmitError(error.response.data.message);
        return;
      }
      setSubmitError("Lozinka nije promenjena. Proverite vezu sa serverom i pokušajte ponovo.");
    }
  };

  return (
    <main className="auth-page">
      <section className="auth-card" aria-labelledby="password-change-title">
        <p className="eyebrow">{session?.firstName} {session?.lastName}</p>
        <h1 id="password-change-title">Promena lozinke je obavezna</h1>
        <p className="intro">
          Prijava je potvrđena, ali pristup poslovnim podacima nije dozvoljen dok
          privremena lozinka ne bude promenjena. Nakon promene biće potrebno da se
          ponovo prijavite novom lozinkom.
        </p>

        <form onSubmit={handleSubmit(onSubmit)} noValidate>
          <label htmlFor="newPassword">Nova lozinka</label>
          <input
            id="newPassword"
            type="password"
            autoComplete="new-password"
            aria-invalid={Boolean(errors.newPassword)}
            {...register("newPassword", {
              required: "Nova lozinka je obavezna.",
              validate: (value) => satisfiesPasswordPolicy(value) || policyMessage,
            })}
          />
          {errors.newPassword && <p className="field-error">{errors.newPassword.message}</p>}

          <label htmlFor="confirmNewPassword">Potvrda nove lozinke</label>
          <input
            id="confirmNewPassword"
            type="password"
            autoComplete="new-password"
            aria-invalid={Boolean(errors.confirmNewPassword)}
            {...register("confirmNewPassword", {
              required: "Potvrda nove lozinke je obavezna.",
              validate: (value) =>
                value === getValues("newPassword")
                || "Nova lozinka i potvrda lozinke se ne podudaraju.",
            })}
          />
          {errors.confirmNewPassword && (
            <p className="field-error">{errors.confirmNewPassword.message}</p>
          )}

          <p className="restricted-note">{policyMessage}</p>

          {submitError && <div className="alert" role="alert">{submitError}</div>}

          <button type="submit" disabled={isSubmitting}>
            {isSubmitting ? "Promena lozinke..." : "Promeni lozinku"}
          </button>
        </form>

        <SignOutButton />
      </section>
    </main>
  );
}
