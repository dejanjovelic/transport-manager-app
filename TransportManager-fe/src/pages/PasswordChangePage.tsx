import axios from "axios";
import { startTransition, useState } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate } from "react-router-dom";
import {
  changePassword,
  type ApiError,
  type PasswordChangeRequest,
} from "../api/authentication";
import { useAuth } from "../context/AuthContextDefinition";
import type { LoginNoticeState } from "../routes/loginNotices";
import { passwordPolicyMessage, satisfiesPasswordPolicy } from "../utils/passwordPolicy";

export function PasswordChangePage() {
  const { clearRevokedSession } = useAuth();
  const navigate = useNavigate();
  const [submitError, setSubmitError] = useState<string | null>(null);
  const {
    register,
    handleSubmit,
    getValues,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<PasswordChangeRequest>();

  // Router navigation runs as a transition, so the session is cleared in the same
  // transition; otherwise the normal-session route would redirect first and drop the notice.
  const leaveForLogin = (state: { passwordChanged: true } | LoginNoticeState) => {
    startTransition(() => {
      navigate("/login", { replace: true, state });
      clearRevokedSession();
    });
  };

  const onSubmit = async (values: PasswordChangeRequest) => {
    setSubmitError(null);
    try {
      await changePassword(values);
      // The server revoked every session of this user, including this one.
      leaveForLogin({ passwordChanged: true });
    } catch (error: unknown) {
      if (!axios.isAxiosError<ApiError>(error)) {
        setSubmitError("Lozinka nije promenjena. Proverite vezu sa serverom i pokušajte ponovo.");
        return;
      }
      if (error.response?.status === 401) {
        leaveForLogin({ notice: "sessionEndedPasswordUnchanged" });
        return;
      }
      const rejection = error.response?.status === 400 ? error.response.data : undefined;
      if (rejection?.code === "CURRENT_PASSWORD_INCORRECT") {
        setError("currentPassword", { type: "server", message: rejection.message });
        return;
      }
      if (rejection?.code === "PASSWORD_UNCHANGED") {
        setError("newPassword", { type: "server", message: rejection.message });
        return;
      }
      setSubmitError(
        rejection?.message
          ?? "Lozinka nije promenjena. Proverite vezu sa serverom i pokušajte ponovo.",
      );
    }
  };

  return (
    <main className="auth-page">
      <section className="auth-card" aria-labelledby="voluntary-password-change-title">
        <h1 id="voluntary-password-change-title">Promena lozinke</h1>
        <p className="intro">
          Nakon promene lozinke sve vaše sesije se završavaju i potrebno je da se
          ponovo prijavite novom lozinkom.
        </p>

        <form onSubmit={handleSubmit(onSubmit)} noValidate>
          <label htmlFor="currentPassword">Trenutna lozinka</label>
          <input
            id="currentPassword"
            type="password"
            autoComplete="current-password"
            aria-invalid={Boolean(errors.currentPassword)}
            {...register("currentPassword", { required: "Trenutna lozinka je obavezna." })}
          />
          {errors.currentPassword && (
            <p className="field-error">{errors.currentPassword.message}</p>
          )}

          <label htmlFor="newPassword">Nova lozinka</label>
          <input
            id="newPassword"
            type="password"
            autoComplete="new-password"
            aria-invalid={Boolean(errors.newPassword)}
            {...register("newPassword", {
              required: "Nova lozinka je obavezna.",
              validate: (value) => satisfiesPasswordPolicy(value) || passwordPolicyMessage,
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

          <p className="restricted-note">{passwordPolicyMessage}</p>

          {submitError && <div className="alert" role="alert">{submitError}</div>}

          <button type="submit" disabled={isSubmitting}>
            {isSubmitting ? "Promena lozinke..." : "Promeni lozinku"}
          </button>
        </form>

        <Link className="page-link" to="/">Nazad</Link>
      </section>
    </main>
  );
}
