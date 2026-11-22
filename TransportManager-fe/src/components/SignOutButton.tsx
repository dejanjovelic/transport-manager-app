import { LogOut } from "lucide-react";
import { useRef, useState } from "react";
import { useAuth } from "../context/AuthContextDefinition";

/** `menu`: the side menu's entry look, with the sign-out icon. */
export function SignOutButton({ variant }: { variant?: "menu" }) {
  const menu = variant === "menu";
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
      // On success the session is cleared completely and the login page is shown.
      await signOut();
    } catch {
      setFailed(true);
    } finally {
      inFlight.current = false;
      setIsPending(false);
    }
  };

  const label = isPending ? "Odjavljivanje..." : "Odjavi se";

  return (
    <div className={menu ? "side-menu__sign-out" : "sign-out"}>
      <button
        type="button"
        className={menu ? "side-menu__entry" : "secondary"}
        onClick={handleClick}
        disabled={isPending}
      >
        {menu ? (
          <>
            <LogOut />
            <span>{label}</span>
          </>
        ) : label}
      </button>
      {failed && (
        <div className="alert" role="alert">
          Odjava nije uspela. Proverite vezu sa serverom i pokušajte ponovo.
        </div>
      )}
    </div>
  );
}
