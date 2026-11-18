import { useState } from "react";
import { useForm } from "react-hook-form";
import { useQuery } from "@tanstack/react-query";
import { ChangeUserRoleDialog } from "../components/ChangeUserRoleDialog";
import { CreateUserDialog } from "../components/CreateUserDialog";
import { DeactivateUserDialog } from "../components/DeactivateUserDialog";
import { EditUserProfileDialog } from "../components/EditUserProfileDialog";
import { ReactivateUserDialog } from "../components/ReactivateUserDialog";
import { ResetUserPasswordDialog } from "../components/ResetUserPasswordDialog";
import { RuleBlockedButton } from "../components/RuleBlockedButton";
import { UnlockUserDialog } from "../components/UnlockUserDialog";
import {
  getUsers,
  userQueryKeys,
  type UserListItem,
  type UserListParams,
  type UserRoleFilter,
  type UserSort,
  type UserStatusFilter,
} from "../api/users";
import { isConnectivityFailure, isForbidden, isUnauthorized } from "../api/requestFailure";
import { useAuth } from "../context/AuthContextDefinition";

/** The LAN edition permits at most this many active accounts; the API enforces it. */
const maxActiveAccounts = 6;

const createLimitExplanation =
  "Novi nalog nije moguće napraviti jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).";

const roleLabels: Record<UserRoleFilter, string> = {
  Administrator: "Administrator",
  Operator: "Operater",
  Viewer: "Posmatrač",
};

const statusOptions: { value: UserStatusFilter; label: string }[] = [
  { value: "active", label: "Aktivni" },
  { value: "inactive", label: "Neaktivni" },
  { value: "all", label: "Svi" },
];

const sortOptions: { value: UserSort; label: string }[] = [
  { value: "lastName", label: "Prezime" },
  { value: "firstName", label: "Ime" },
  { value: "username", label: "Korisničko ime" },
];

type Filters = {
  status: UserStatusFilter;
  role: UserRoleFilter | "";
  search: string;
  sort: UserSort;
};

const defaultFilters: Filters = { status: "active", role: "", search: "", sort: "lastName" };

function toParams(filters: Filters, page: number): UserListParams {
  const params: UserListParams = { page, status: filters.status, sort: filters.sort };
  if (filters.role !== "") {
    params.role = filters.role;
  }
  if (filters.search !== "") {
    params.search = filters.search;
  }
  return params;
}

function UserFilters({ filters, onChange }: { filters: Filters; onChange: (filters: Filters) => void }) {
  const { register, handleSubmit, getValues } = useForm<{ search: string }>({ defaultValues: { search: filters.search } });

  // Every change applies the text currently in the search field, so the list always matches
  // what the controls show; typing alone still sends nothing.
  function apply(change: Partial<Filters>) {
    onChange({ ...filters, ...change, search: getValues("search").trim() });
  }

  return (
    <form
      className="user-filters"
      role="search"
      onSubmit={handleSubmit(() => apply({}))}
    >
      <div className="user-filters__field">
        <label htmlFor="user-status">Status</label>
        <select
          id="user-status"
          value={filters.status}
          onChange={(event) => apply({ status: event.target.value as UserStatusFilter })}
        >
          {statusOptions.map((option) => (
            <option key={option.value} value={option.value}>{option.label}</option>
          ))}
        </select>
      </div>
      <div className="user-filters__field">
        <label htmlFor="user-role">Uloga</label>
        <select
          id="user-role"
          value={filters.role}
          onChange={(event) => apply({ role: event.target.value as UserRoleFilter | "" })}
        >
          <option value="">Sve uloge</option>
          {(Object.keys(roleLabels) as UserRoleFilter[]).map((role) => (
            <option key={role} value={role}>{roleLabels[role]}</option>
          ))}
        </select>
      </div>
      <div className="user-filters__field">
        <label htmlFor="user-sort">Sortiranje</label>
        <select
          id="user-sort"
          value={filters.sort}
          onChange={(event) => apply({ sort: event.target.value as UserSort })}
        >
          {sortOptions.map((option) => (
            <option key={option.value} value={option.value}>{option.label}</option>
          ))}
        </select>
      </div>
      <div className="user-filters__field user-filters__search">
        <label htmlFor="user-search">Pretraga</label>
        <div className="user-filters__search-row">
          <input
            id="user-search"
            type="search"
            placeholder="Korisničko ime, ime ili prezime"
            {...register("search")}
          />
          <button type="submit">Pretraži</button>
        </div>
      </div>
    </form>
  );
}

function RoleCell({ role }: { role: UserListItem["role"] }) {
  // No role or several roles: the account needs a role change.
  if (role === null) {
    return <span className="user-flag user-flag--warning">Neispravna uloga</span>;
  }
  return <>{role in roleLabels ? roleLabels[role as UserRoleFilter] : role}</>;
}

/** The reason a deactivated account's edit or role action is blocked; the API rejects both with the same text. */
const inactiveEditExplanation = "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.";

/** The reason the role action is blocked on the administrator's own row; the API rejects it as well. */
const ownRoleExplanation = "Ulogu vašeg naloga može da promeni drugi administrator.";

/** The reason the deactivate action is blocked on the administrator's own row; the API rejects it as well. */
const ownDeactivateExplanation = "Vaš nalog može da deaktivira drugi administrator.";

/** The reason the password reset is blocked on the administrator's own row; the API rejects it as well. */
const ownResetExplanation =
  "Lozinku vašeg naloga može da resetuje drugi administrator. Svoju lozinku menjate preko veze Promeni lozinku.";

/** The reason the password reset is blocked on a deactivated account; the API rejects it with the same text. */
const inactiveResetExplanation = "Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.";

/** The reason the unlock is blocked on the administrator's own row; the API rejects it as well. */
const ownUnlockExplanation = "Vaš nalog može da otključa drugi administrator.";

/** The reason the unlock is blocked on a deactivated account; the API rejects it with the same text. */
const inactiveUnlockExplanation = "Nalog je neaktivan i ne može se otključati.";

/** The reason the unlock is blocked on an account without a running lockout; the API would change nothing. */
const notLockedUnlockExplanation = "Nalog nije zaključan.";

/** The reason the reactivate action is blocked at the active-account limit; the API rejects it as well. */
const reactivateLimitExplanation =
  "Nalog nije moguće ponovo aktivirati jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).";

function UserRow({
  user,
  isOwn,
  limitReached,
  onEdit,
  onChangeRole,
  onDeactivate,
  onReactivate,
  onResetPassword,
  onUnlock,
}: {
  user: UserListItem;
  isOwn: boolean;
  limitReached: boolean;
  onEdit: (id: string) => void;
  onChangeRole: (id: string) => void;
  onDeactivate: (user: UserListItem) => void;
  onReactivate: (user: UserListItem) => void;
  onResetPassword: (user: UserListItem) => void;
  onUnlock: (user: UserListItem) => void;
}) {
  // The own account is checked first: an administrator's own row is always active.
  const roleExplanation = isOwn ? ownRoleExplanation : user.isActive ? null : inactiveEditExplanation;
  const resetExplanation = isOwn ? ownResetExplanation : user.isActive ? null : inactiveResetExplanation;
  const unlockExplanation = isOwn
    ? ownUnlockExplanation
    : !user.isActive
      ? inactiveUnlockExplanation
      : user.isLockedOut
        ? null
        : notLockedUnlockExplanation;
  return (
    <tr className={user.isActive ? undefined : "users-table__row--inactive"}>
      <td>{user.username}</td>
      <td>{user.firstName} {user.lastName}</td>
      <td><RoleCell role={user.role} /></td>
      <td>
        {user.isActive ? "Aktivan" : <span className="user-flag user-flag--inactive">Neaktivan</span>}
      </td>
      <td>{user.email}</td>
      <td>{user.phoneNumber}</td>
      <td>
        {user.isLockedOut && <span className="user-flag">Zaključan</span>}
        {user.mustChangePassword && <span className="user-flag">Čeka promenu lozinke</span>}
      </td>
      <td className="users-table__actions">
        <RuleBlockedButton
          className="secondary"
          blockedReason={user.isActive ? null : inactiveEditExplanation}
          reasonId={`edit-disabled-${user.id}`}
          onClick={() => onEdit(user.id)}
        >
          Izmeni podatke
        </RuleBlockedButton>
        <RuleBlockedButton
          className="secondary"
          blockedReason={roleExplanation}
          reasonId={`role-disabled-${user.id}`}
          onClick={() => onChangeRole(user.id)}
        >
          Promeni ulogu
        </RuleBlockedButton>
        <RuleBlockedButton
          className="secondary"
          blockedReason={resetExplanation}
          reasonId={`reset-disabled-${user.id}`}
          onClick={() => onResetPassword(user)}
        >
          Resetuj lozinku
        </RuleBlockedButton>
        <RuleBlockedButton
          className="secondary"
          blockedReason={unlockExplanation}
          reasonId={`unlock-disabled-${user.id}`}
          onClick={() => onUnlock(user)}
        >
          Otključaj
        </RuleBlockedButton>
        {/* One place for the status action: an active account can be deactivated, a deactivated one reactivated. */}
        {user.isActive ? (
          <RuleBlockedButton
            className="secondary"
            blockedReason={isOwn ? ownDeactivateExplanation : null}
            reasonId={`deactivate-disabled-${user.id}`}
            onClick={() => onDeactivate(user)}
          >
            Deaktiviraj
          </RuleBlockedButton>
        ) : (
          <RuleBlockedButton
            className="secondary"
            blockedReason={limitReached ? reactivateLimitExplanation : null}
            reasonId={`reactivate-disabled-${user.id}`}
            onClick={() => onReactivate(user)}
          >
            Ponovo aktiviraj
          </RuleBlockedButton>
        )}
      </td>
    </tr>
  );
}

function ListFailure({ error }: { error: unknown }) {
  // A 401 is a confirmed session loss handled centrally, and a connectivity failure has its
  // own notice with a retry; neither is a list problem.
  if (isUnauthorized(error) || isConnectivityFailure(error)) {
    return null;
  }
  if (isForbidden(error)) {
    return <p className="alert" role="alert">Nemate pravo pristupa ovoj stranici.</p>;
  }
  return <p className="alert" role="alert">Lista korisnika trenutno nije dostupna.</p>;
}

export function UsersPage() {
  const [page, setPage] = useState(1);
  const [filters, setFilters] = useState(defaultFilters);
  const [creating, setCreating] = useState(false);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [changingRoleId, setChangingRoleId] = useState<string | null>(null);
  const [deactivating, setDeactivating] = useState<UserListItem | null>(null);
  const [reactivating, setReactivating] = useState<UserListItem | null>(null);
  const [resettingPassword, setResettingPassword] = useState<UserListItem | null>(null);
  const [unlocking, setUnlocking] = useState<UserListItem | null>(null);
  // Usernames are immutable, so the own row is recognized by the session's username.
  const ownUsername = useAuth().session?.username;
  const params = toParams(filters, page);
  const users = useQuery({
    queryKey: [...userQueryKeys.list, params],
    queryFn: () => getUsers(params),
    retry: false,
  });

  function changeFilters(next: Filters) {
    // Any change starts again from the first page of the new result.
    setFilters(next);
    setPage(1);
  }
  const list = users.data;
  const activeAccountCount = list ? Number(list.activeAccountCount) : 0;
  const totalPages = list ? Number(list.totalPages) : 0;
  // The count can exceed the limit (after --recover-admin), so "reached" means at or above it.
  const limitReached = activeAccountCount >= maxActiveAccounts;

  return (
    <main className="private-page users-page">
      <section>
        <p className="eyebrow">TransportManager</p>
        <h1>Korisnici</h1>
        <div className="user-actions">
          {/* Until the list arrives the count is unknown, so the action waits for the server. */}
          <RuleBlockedButton
            disabled={!list}
            blockedReason={list && limitReached ? createLimitExplanation : null}
            reasonId="create-user-disabled"
            tooltipSide="end"
            onClick={() => setCreating(true)}
          >
            Novi korisnik
          </RuleBlockedButton>
        </div>
        {creating && <CreateUserDialog roleLabels={roleLabels} onClose={() => setCreating(false)} />}
        {editingId !== null && (
          <EditUserProfileDialog key={editingId} userId={editingId} onClose={() => setEditingId(null)} />
        )}
        {changingRoleId !== null && (
          <ChangeUserRoleDialog
            key={changingRoleId}
            userId={changingRoleId}
            roleLabels={roleLabels}
            onClose={() => setChangingRoleId(null)}
          />
        )}
        {deactivating !== null && (
          <DeactivateUserDialog key={deactivating.id} user={deactivating} onClose={() => setDeactivating(null)} />
        )}
        {reactivating !== null && (
          <ReactivateUserDialog key={reactivating.id} user={reactivating} onClose={() => setReactivating(null)} />
        )}
        {resettingPassword !== null && (
          <ResetUserPasswordDialog
            key={resettingPassword.id}
            user={resettingPassword}
            onClose={() => setResettingPassword(null)}
          />
        )}
        {unlocking !== null && (
          <UnlockUserDialog key={unlocking.id} user={unlocking} onClose={() => setUnlocking(null)} />
        )}
        <UserFilters filters={filters} onChange={changeFilters} />
        {users.isPending && <p>Učitavanje korisnika...</p>}
        {users.isError && <ListFailure error={users.error} />}
        {list && (
          <>
            <p>Aktivnih naloga: {activeAccountCount}</p>
            {activeAccountCount > maxActiveAccounts && (
              <p className="alert" role="alert">
                Aktivno je {activeAccountCount} naloga, a dozvoljeno je najviše {maxActiveAccounts}. Broj
                aktivnih naloga može se smanjiti samo deaktivacijom.
              </p>
            )}
            <div className="table-scroll">
              <table className="users-table">
                <thead>
                  <tr>
                    <th scope="col">Korisničko ime</th>
                    <th scope="col">Ime i prezime</th>
                    <th scope="col">Uloga</th>
                    <th scope="col">Status</th>
                    <th scope="col">E-pošta</th>
                    <th scope="col">Telefon</th>
                    <th scope="col">Oznake</th>
                    <th scope="col">Radnje</th>
                  </tr>
                </thead>
                <tbody>
                  {list.items.map((user) => (
                    <UserRow
                      key={user.id}
                      user={user}
                      isOwn={user.username === ownUsername}
                      limitReached={limitReached}
                      onEdit={setEditingId}
                      onChangeRole={setChangingRoleId}
                      onDeactivate={setDeactivating}
                      onReactivate={setReactivating}
                      onResetPassword={setResettingPassword}
                      onUnlock={setUnlocking}
                    />
                  ))}
                </tbody>
              </table>
            </div>
            {totalPages > 1 && (
              <nav className="pagination" aria-label="Stranice">
                <button
                  type="button"
                  className="secondary"
                  disabled={page <= 1}
                  onClick={() => setPage((current) => current - 1)}
                >
                  Prethodna
                </button>
                <span>Strana {page} od {totalPages}</span>
                <button
                  type="button"
                  className="secondary"
                  disabled={page >= totalPages}
                  onClick={() => setPage((current) => current + 1)}
                >
                  Sledeća
                </button>
              </nav>
            )}
          </>
        )}
      </section>
    </main>
  );
}
