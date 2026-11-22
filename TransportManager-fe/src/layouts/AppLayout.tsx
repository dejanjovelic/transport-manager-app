import { ChevronRight, KeyRound, Menu, Truck } from "lucide-react";
import { Fragment, useCallback, useEffect, useRef, useState } from "react";
import { NavLink, Outlet, useLocation } from "react-router-dom";
import { SignOutButton } from "../components/SignOutButton";
import { useAuth } from "../context/AuthContextDefinition";
import { narrowLayoutMaxWidthPx } from "../utils/narrowLayout";
import { roleLabel } from "../utils/roleLabels";
import { menuGroupsFor, pageTrail, passwordChangeEntry } from "./menuEntries";

const sideMenuId = "side-menu";

function initials(firstName: string | undefined, lastName: string | undefined): string {
  return `${firstName?.charAt(0) ?? ""}${lastName?.charAt(0) ?? ""}`.toUpperCase();
}

const entryClassName = ({ isActive }: { isActive: boolean }) =>
  isActive ? "side-menu__entry side-menu__entry--active" : "side-menu__entry";

/**
 * The shared layout of every normal-session page: the side menu, the top bar with the page
 * trail, and the page itself. On a narrow screen the menu opens over the page from the top
 * bar's menu button; the page is inert meanwhile.
 */
export function AppLayout() {
  const { session } = useAuth();
  const { pathname, key: locationKey } = useLocation();
  // `returnFocus`: whether closing moves focus to the menu button. Focus can return only once
  // the top bar is no longer inert, so it is moved in an effect after the commit that closed it.
  const [menu, setMenu] = useState({ open: false, returnFocus: false });
  const menuOpen = menu.open;
  const sideMenu = useRef<HTMLElement>(null);
  const menuButton = useRef<HTMLButtonElement>(null);
  const firstEntry = useRef<HTMLAnchorElement>(null);

  const closeMenu = useCallback(() => setMenu({ open: false, returnFocus: true }), []);

  // Every change of page closes the open menu, also the browser's Back and Forward.
  const [shownLocationKey, setShownLocationKey] = useState(locationKey);
  if (locationKey !== shownLocationKey) {
    setShownLocationKey(locationKey);
    if (menuOpen) {
      closeMenu();
    }
  }

  useEffect(() => {
    if (menu.open) {
      firstEntry.current?.focus();
    } else if (menu.returnFocus) {
      menuButton.current?.focus();
    }
  }, [menu]);

  // An open menu closes when the screen becomes wide, so the page never stays inert. Focus stays
  // where it is, because the menu is then shown at the side and the menu button is hidden.
  useEffect(() => {
    if (!menuOpen || typeof window.matchMedia !== "function") {
      return undefined;
    }
    const narrow = window.matchMedia(`screen and (max-width: ${narrowLayoutMaxWidthPx}px)`);
    const onChange = () => {
      if (!narrow.matches) {
        setMenu({ open: false, returnFocus: false });
      }
    };
    narrow.addEventListener("change", onChange);
    return () => narrow.removeEventListener("change", onChange);
  }, [menuOpen]);

  // Escape closes the open menu while focus is in it or nowhere (after a click on plain text).
  // Escape in the session warning, which stays usable above the menu, leaves the menu open.
  useEffect(() => {
    if (!menuOpen) {
      return undefined;
    }
    const onKeyDown = (event: KeyboardEvent) => {
      const focused = document.activeElement;
      const focusInMenuOrNowhere =
        focused === null || focused === document.body || sideMenu.current?.contains(focused) === true;
      if (event.key === "Escape" && focusInMenuOrNowhere) {
        closeMenu();
      }
    };
    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [menuOpen, closeMenu]);

  const chooseEntry = () => {
    if (menuOpen) {
      closeMenu();
    }
  };

  const groups = menuGroupsFor(session?.role);
  const trail = pageTrail(pathname);
  const role = roleLabel(session?.role);

  return (
    <div className={menuOpen ? "app-layout app-layout--menu-open" : "app-layout"}>
      <aside ref={sideMenu} id={sideMenuId} className="side-menu">
        <div className="brand side-menu__brand">
          <span className="brand__logo" aria-hidden="true">
            <Truck />
          </span>
          <span className="brand__name">
            Transport<span>Manager</span>
          </span>
        </div>

        <nav className="side-menu__nav" aria-label="Meni">
          {groups.map((group, groupIndex) => {
            const headingId = `side-menu-group-${groupIndex}`;
            return (
              <Fragment key={group.label}>
                <p className="side-menu__group" id={headingId}>{group.label}</p>
                <ul className="side-menu__list" aria-labelledby={headingId}>
                  {group.entries.map((entry, entryIndex) => (
                    <li key={entry.path}>
                      <NavLink
                        ref={groupIndex === 0 && entryIndex === 0 ? firstEntry : undefined}
                        to={entry.path}
                        end
                        className={entryClassName}
                        onClick={chooseEntry}
                      >
                        <entry.icon />
                        <span>{entry.label}</span>
                      </NavLink>
                    </li>
                  ))}
                </ul>
              </Fragment>
            );
          })}
        </nav>

        <div className="side-menu__user">
          <div className="user-box">
            <span className="user-box__initials" aria-hidden="true">
              {initials(session?.firstName, session?.lastName)}
            </span>
            <div className="user-box__text">
              <p className="user-box__name">{session?.firstName} {session?.lastName}</p>
              {role && <p className="user-box__role">{role}</p>}
            </div>
          </div>
          <NavLink to={passwordChangeEntry.path} end className={entryClassName} onClick={chooseEntry}>
            <KeyRound />
            <span>{passwordChangeEntry.label}</span>
          </NavLink>
          <SignOutButton variant="menu" />
        </div>
      </aside>

      {menuOpen && <div className="app-layout__backdrop" data-testid="side-menu-backdrop" onClick={closeMenu} />}

      <div className="app-layout__main" inert={menuOpen}>
        <header className="top-bar">
          <button
            ref={menuButton}
            type="button"
            className="ghost icon-button top-bar__menu-button"
            aria-label="Meni"
            aria-expanded={menuOpen}
            aria-controls={sideMenuId}
            onClick={() => setMenu({ open: true, returnFocus: false })}
          >
            <Menu />
          </button>
          <div className="top-bar__trail">
            {trail.map((part, index) => (
              <Fragment key={part}>
                {index > 0 && <ChevronRight />}
                {index === trail.length - 1 ? <strong>{part}</strong> : <span>{part}</span>}
              </Fragment>
            ))}
          </div>
        </header>
        <div className="app-layout__content">
          <Outlet />
        </div>
      </div>
    </div>
  );
}
