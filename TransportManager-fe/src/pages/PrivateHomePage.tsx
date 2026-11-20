import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { verifyNormalAccess } from "../api/authentication";
import { isUnauthorized } from "../api/requestFailure";
import { SignOutButton } from "../components/SignOutButton";
import { useAuth } from "../context/AuthContextDefinition";

export function PrivateHomePage() {
  const { session } = useAuth();
  const access = useQuery({
    queryKey: ["application-access"],
    // The endpoint answers 204 without a body; TanStack Query rejects undefined data.
    queryFn: async () => {
      await verifyNormalAccess();
      return true;
    },
    retry: false,
  });

  return (
    <main className="private-page">
      <section>
        <p className="eyebrow">TransportManager</p>
        <h1>Dobro došli, {session?.firstName}.</h1>
        {access.isPending && <p>Provera pristupa...</p>}
        {/* A 401 is a confirmed session loss, handled centrally, not an access problem. */}
        {access.isError && !isUnauthorized(access.error) && <p role="alert">Privatni sadržaj trenutno nije dostupan.</p>}
        <Link className="page-link" to="/lozinka">Promeni lozinku</Link>
        <Link className="page-link" to="/vozaci">Vozači</Link>
        {session?.role === "Administrator" && <Link className="page-link" to="/korisnici">Korisnici</Link>}
        <SignOutButton />
      </section>
    </main>
  );
}
