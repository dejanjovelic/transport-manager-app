import { Building2, IdCard, LayoutDashboard, MapPin, Truck, Users, type LucideIcon } from "lucide-react";

export interface MenuEntry {
  path: string;
  label: string;
  icon: LucideIcon;
}

export interface MenuGroup {
  label: string;
  entries: MenuEntry[];
}

interface MenuEntryDefinition extends MenuEntry {
  /** Who may open the page; omitted for every role. A convenience only: guards and the API enforce access. */
  visibleTo?: (role: string | undefined) => boolean;
}

const isAdministrator = (role: string | undefined) => role === "Administrator";

// Only pages that exist; each later page adds its own entry here.
const menuDefinition: { label: string; entries: MenuEntryDefinition[] }[] = [
  {
    label: "Glavni meni",
    entries: [
      { path: "/", label: "Početna", icon: LayoutDashboard },
      { path: "/vozaci", label: "Vozači", icon: IdCard },
      { path: "/vozila", label: "Vozila", icon: Truck },
    ],
  },
  {
    label: "Šifarnici",
    entries: [
      { path: "/klijenti", label: "Klijenti", icon: Building2 },
      { path: "/gradovi", label: "Gradovi", icon: MapPin },
    ],
  },
  {
    label: "Administracija",
    entries: [{ path: "/korisnici", label: "Korisnici", icon: Users, visibleTo: isAdministrator }],
  },
];

/** The password page is reached from the user box, so it belongs to no group. */
export const passwordChangeEntry = { path: "/lozinka", label: "Promeni lozinku" } as const;

/** The groups and entries the role may open; a group without entries is left out. */
export function menuGroupsFor(role: string | undefined): MenuGroup[] {
  return menuDefinition
    .map((group) => ({
      label: group.label,
      entries: group.entries
        .filter((entry) => entry.visibleTo?.(role) ?? true)
        .map(({ path, label, icon }) => ({ path, label, icon })),
    }))
    .filter((group) => group.entries.length > 0);
}
