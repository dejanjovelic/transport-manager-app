import { useAuth } from "../context/AuthContextDefinition";

export function PasswordChangeRequiredPage() {
  const { session } = useAuth();

  return (
    <main className="auth-page">
      <section className="auth-card" aria-labelledby="password-change-title">
        <p className="eyebrow">{session?.firstName} {session?.lastName}</p>
        <h1 id="password-change-title">Promena lozinke je obavezna</h1>
        <p>
          Prijava je potvrđena, ali pristup poslovnim podacima nije dozvoljen dok
          privremena lozinka ne bude promenjena.
        </p>
        <p className="restricted-note">
          Obrazac za promenu privremene lozinke biće omogućen u sledećem koraku.
        </p>
      </section>
    </main>
  );
}
