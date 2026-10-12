import { useQuery } from "@tanstack/react-query";
import { verifyNormalAccess } from "../api/authentication";
import { SignOutButton } from "../components/SignOutButton";
import { useAuth } from "../context/AuthContextDefinition";

export function PrivateHomePage() {
  const { session } = useAuth();
  const access = useQuery({
    queryKey: ["application-access"],
    queryFn: verifyNormalAccess,
    retry: false,
  });

  return (
    <main className="private-page">
      <section>
        <p className="eyebrow">TransportManager</p>
        <h1>Dobro došli, {session?.firstName}.</h1>
        {access.isPending && <p>Provera pristupa...</p>}
        {access.isError && <p role="alert">Privatni sadržaj trenutno nije dostupan.</p>}
        <SignOutButton />
      </section>
    </main>
  );
}
