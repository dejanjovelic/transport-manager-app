/**
 * The widest screen, in CSS pixels, on which the side menu is hidden behind the menu button and
 * opens below the top bar (docs/DESIGN.md, "Application frame"). Only the side menu uses it; the
 * narrow layout keeps `narrowLayoutMaxWidthPx`. Must equal `$side-menu-hidden-max` in
 * `src/styles/_breakpoints.scss`; a test compares the two.
 */
export const sideMenuHiddenMaxWidthPx = 1520;

/** The media query that matches while the side menu is hidden behind the menu button. */
export const sideMenuHiddenQuery = `screen and (max-width: ${sideMenuHiddenMaxWidthPx}px)`;
