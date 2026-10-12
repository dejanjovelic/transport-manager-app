import { useRef, useState } from "react";
import { useAuth } from "../context/AuthContextDefinition";

export function SignOutButton() {
  const { signOut } = useAuth();
  const [isPending, setIsPending] = useState(false);
  const [failed, setFailed] = useState(false);
  // Guards against a second click before the disabled state has rendered.
  const inFlight = useRef(false);

  const handleClick = async () => {
    if (inFlight.current) {
      return;
    }
    inFlight.current = true;
    setIsPending(true);
    setFailed(false);
    try {
      // On success the auth state is cleared and the route guards show the login page.
      await signOut();
    } catch {
      setFailed(true);
    } finally {
      inFlight.current = false;
      setIsPending(false);
    }
  };

  return (
    <div className="sign-out">
      <button type="button" className="secondary" onClick={handleClick} disabled={isPending}>
        {isPending ? "Odjavljivanje..." : "Odjavi se"}
      </button>
      {failed && (
        <div className="alert" role="alert">
          Odjava nije uspela. Proverite vezu sa serverom i pokušajte ponovo.
        </div>
      )}
    </div>
  );
}
