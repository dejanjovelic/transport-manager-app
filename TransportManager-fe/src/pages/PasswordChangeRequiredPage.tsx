import axios from "axios";
import { useState } from "react";
import { useForm } from "react-hook-form";
import {
  replaceTemporaryPassword,
  type ApiError,
  type MandatoryPasswordChangeRequest,
} from "../api/authentication";
import { isUnauthorized } from "../api/requestFailure";
import { Brand } from "../components/Brand";
import { SignOutButton } from "../components/SignOutButton";
import { useAuth } from "../context/AuthContextDefinition";
import {
  isUncertainPasswordChangeFailure,
  passwordChangeUncertainMessage,
} from "../utils/passwordChangeOutcome";
import {
  passwordPolicyMessage as policyMessage,
  satisfiesPasswordPolicy,
} from "../utils/passwordPolicy";

export function PasswordChangeRequiredPage() {
  const { session, confirmLoss, beginPasswordChange, markPasswordOutcomeUncertain } = useAuth();
  const [submitError, setSubmitError] = useState<string | null>(null);
  const {
    register,
    handleSubmit,
    getValues,
    formState: { errors, isSubmitting },
  } = useForm<MandatoryPasswordChangeRequest>();

  const onSubmit = async (values: MandatoryPasswordChangeRequest) => {
    setSubmitError(null);
    // A 401 to a request started by the same press may arrive first; this outcome decides.
    const finishPasswordChange = beginPasswordChange();
    try {
      await replaceTemporaryPassword(values);
      // The server revoked every session of this user.
      confirmLoss("passwordChanged");
    } catch (error: unknown) {
      if (isUncertainPasswordChangeFailure(error)) {
        markPasswordOutcomeUncertain();
        setSubmitError(passwordChangeUncertainMessage);
        return;
      }
      if (isUnauthorized(error)) {
        // Confirmed loss of the restricted session; the interceptor reports it as well.
        confirmLoss("sessionExpired");
        return;
      }
      if (
        axios.isAxiosError<ApiError>(error)
        && error.response?.status === 400
        && error.response.data?.message
      ) {
        setSubmitError(error.response.data.message);
        return;
      }
      setSubmitError("Lozinka nije promenjena. Proverite vezu sa serverom i pokušajte ponovo.");
    } finally {
      finishPasswordChange();
    }
  };

  return (
    <main className="auth-page">
      <section className="auth-card" aria-labelledby="password-change-title">
        <Brand className="auth-card__brand" />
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
