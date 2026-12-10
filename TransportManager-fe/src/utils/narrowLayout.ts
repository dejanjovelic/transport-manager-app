/**
 * The widest screen, in CSS pixels, that uses the narrow layout. Must equal
 * `$narrow-layout-max` in `src/styles/_breakpoints.scss`; a test compares the two.
 */
export const narrowLayoutMaxWidthPx = 860;

/**
 * The media query of the narrow layout. `screen` alone does not make a printed list a table:
 * Edge and Firefox still report this query as matching when printing starts. `useNarrowLayout()`
 * reports the wide layout from `beforeprint` until `afterprint`, and that is what prints the table
 * from a narrow window.
 */
export const narrowLayoutQuery = `screen and (max-width: ${narrowLayoutMaxWidthPx}px)`;
