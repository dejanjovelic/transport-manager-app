/** The decorative initials shown for a person: first letters of the first and last name, upper case. */
export function initials(firstName: string | undefined, lastName: string | undefined): string {
  return `${firstName?.charAt(0) ?? ""}${lastName?.charAt(0) ?? ""}`.toUpperCase();
}
