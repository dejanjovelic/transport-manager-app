import { KeyRound, Menu } from "lucide-react";
import { Fragment, useCallback, useEffect, useRef, useState } from "react";
import { NavLink, Outlet, useLocation } from "react-router-dom";
import { Brand } from "../components/Brand";
import { useDialogLayer } from "../components/DialogLayerDefinition";
import { SignOutButton } from "../components/SignOutButton";
import { useAuth } from "../context/AuthContextDefinition";
import { focusables, nextInCycle } from "../utils/focusables";
import { initials } from "../utils/initials";
import { roleLabel } from "../utils/roleLabels";
import { sideMenuHiddenQuery } from "../utils/sideMenuLayout";
import { menuGroupsFor, passwordChangeEntry } from "./menuEntries";

const sideMenuId = "side-menu";

const entryClassName = ({ isActive }: { isActive: boolean }) =>
  isActive ? "side-menu__entry side-menu__entry--active" : "side-menu__entry";

/**
 * The shared layout of every normal-session page: the full-width top bar with the menu button
 * and the brand, the side menu, and the page itself. At 1520 px or less the menu is hidden behind
 * the menu button and opens below the top bar; meanwhile only the page is inert, and Tab cycles through the top bar, the menu, and a
 * visible session warning (docs/DESIGN.md, "Application frame").
 */
export function AppLayout() {
  const { session } = useAuth();
  const { key: locationKey } = useLocation();
  const companions = useDialogLayer()?.companions;
  // `returnFocus`: whether closing moves focus to the menu button. It is moved in an effect after
  // the commit that closed the menu, once the page is no longer inert and the menu is hidden.
  const [menu, setMenu] = useState({ open: false, returnFocus: false });
  const menuOpen = menu.open;
  const sideMenu = useRef<HTMLElement>(null);
  const topBar = useRef<HTMLElement>(null);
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

  // An open menu closes when the screen becomes wider than 1520 px, so the page never stays inert.
  // Focus stays where it is, because the menu is then shown at the side and the menu button is
  // hidden. Crossing only the 860 px narrow-layout breakpoint leaves the menu open.
  useEffect(() => {
    if (!menuOpen || typeof window.matchMedia !== "function") {
      return undefined;
    }
    const menuHidden = window.matchMedia(sideMenuHiddenQuery);
    const onChange = () => {
      if (!menuHidden.matches) {
        setMenu({ open: false, returnFocus: false });
      }
    };
    menuHidden.addEventListener("change", onChange);
    return () => menuHidden.removeEventListener("change", onChange);
  }, [menuOpen]);

  // Escape closes the open menu while focus is in the top bar, the menu, or nowhere (after a
  // click on plain text). Escape in the session warning, which stays usable above the menu,
  // leaves the menu open. Tab cycles through the top bar, the menu, and the session warning.
  // While the session check hides the content (the layout is inert), the layout handles no keys.
  useEffect(() => {
    if (!menuOpen) {
      return undefined;
    }
    const onKeyDown = (event: KeyboardEvent) => {
      const bar = topBar.current;
      const menuElement = sideMenu.current;
      if (!bar || !menuElement || menuElement.closest("[inert]") !== null) {
        return;
      }
      if (event.key === "Escape") {
        const focused = document.activeElement;
        const focusInFrameOrNowhere =
          focused === null || focused === document.body || bar.contains(focused) || menuElement.contains(focused);
        if (focusInFrameOrNowhere) {
          closeMenu();
        }
        return;
      }
      if (event.key !== "Tab") {
        return;
      }
      event.preventDefault();
      const cycle = [...focusables(bar), ...focusables(menuElement), ...(companions?.() ?? []).flatMap(focusables)];
      nextInCycle(cycle, document.activeElement, event.shiftKey).focus();
    };
    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [menuOpen, closeMenu, companions]);

  const chooseEntry = () => {
    if (menuOpen) {
      closeMenu();
    }
  };

  const groups = menuGroupsFor(session?.role);
  const role = roleLabel(session?.role);

  return (
    <div className={menuOpen ? "app-layout app-layout--menu-open" : "app-layout"}>
      <header ref={topBar} className="top-bar">
        <button
          ref={menuButton}
          type="button"
          className="ghost icon-button top-bar__menu-button"
          aria-label="Meni"
          aria-expanded={menuOpen}
          aria-controls={sideMenuId}
          onClick={() => (menuOpen ? closeMenu() : setMenu({ open: true, returnFocus: false }))}
        >
          <Menu />
        </button>
        {/* Following it changes the page, which closes an open menu. */}
        <Brand className="top-bar__brand" homeLink />
      </header>

      <div className="app-layout__workspace">
        <aside ref={sideMenu} id={sideMenuId} className="side-menu">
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
          <div className="app-layout__content">
            <Outlet />
          </div>
        </div>
      </div>
    </div>
  );
}
