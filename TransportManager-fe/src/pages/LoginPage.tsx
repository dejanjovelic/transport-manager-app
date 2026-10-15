import axios from "axios";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { Navigate, useLocation, useNavigate } from "react-router-dom";
import type { ApiError, SignInRequest } from "../api/authentication";
import { useAuth } from "../context/AuthContextDefinition";
import { readLoginNotice } from "../routes/loginNotices";

const genericFailure = "Prijava nije uspela. Proverite korisničko ime i lozinku.";

export function LoginPage() {
  const { status, session, signIn } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const passwordChanged =
    (location.state as { passwordChanged?: boolean } | null)?.passwordChanged === true;
  const notice = readLoginNotice(location.state);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<SignInRequest>();

  if (status === "authenticated") {
    return <Navigate to={session?.requiresPasswordChange ? "/promena-lozinke" : "/"} replace />;
  }

  const onSubmit = async (values: SignInRequest) => {
    setSubmitError(null);
    try {
      const currentSession = await signIn(values);
      navigate(currentSession.requiresPasswordChange ? "/promena-lozinke" : "/", {
        replace: true,
      });
    } catch (error: unknown) {
      if (axios.isAxiosError<ApiError>(error) && error.response?.status === 401) {
        setSubmitError(genericFailure);
        return;
      }
      setSubmitError("Trenutno nije moguće povezivanje sa serverom. Pokušajte ponovo.");
    }
  };

  return (
    <main className="auth-page">
      <section className="auth-card" aria-labelledby="login-title">
        <div className="brand-mark" aria-hidden="true">TM</div>
        <p className="eyebrow">TransportManager</p>
        <h1 id="login-title">Prijava</h1>
        <p className="intro">Unesite korisničko ime i lozinku za pristup aplikaciji.</p>

        {passwordChanged && (
          <div className="notice" role="status">
            Lozinka je uspešno promenjena. Prijavite se novom lozinkom.
          </div>
        )}

        {notice && <div className="notice" role="status">{notice}</div>}

        <form onSubmit={handleSubmit(onSubmit)} noValidate>
          <label htmlFor="username">Korisničko ime</label>
          <input
            id="username"
            autoComplete="username"
            aria-invalid={Boolean(errors.username)}
            {...register("username", { required: "Korisničko ime je obavezno." })}
          />
          {errors.username && <p className="field-error">{errors.username.message}</p>}

          <label htmlFor="password">Lozinka</label>
          <input
            id="password"
            type="password"
            autoComplete="current-password"
            aria-invalid={Boolean(errors.password)}
            {...register("password", { required: "Lozinka je obavezna." })}
          />
          {errors.password && <p className="field-error">{errors.password.message}</p>}

          {submitError && <div className="alert" role="alert">{submitError}</div>}

          <button type="submit" disabled={isSubmitting}>
            {isSubmitting ? "Prijavljivanje..." : "Prijavi se"}
          </button>
        </form>

        <p className="lockout-guidance">
          Nakon 5 neuspešnih pokušaja nalog se privremeno zaključava na 15 minuta.
          Ako ne možete da se prijavite, sačekajte 15 minuta i pokušajte ponovo.
        </p>
      </section>
    </main>
  );
}
