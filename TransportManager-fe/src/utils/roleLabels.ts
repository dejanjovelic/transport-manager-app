import type { UserRoleFilter } from "../api/users";

/** Serbian labels of the roles, in the order they are offered. */
export const roleLabels: Record<UserRoleFilter, string> = {
  Administrator: "Administrator",
  Operator: "Operater",
  Viewer: "Posmatrač",
};

/** The label of a role, or nothing for a value that is not a known role. */
export function roleLabel(role: string | null | undefined): string | null {
  return role != null && role in roleLabels ? roleLabels[role as UserRoleFilter] : null;
}
