import { useState } from "react";
import { useForm } from "react-hook-form";
import { useQuery } from "@tanstack/react-query";
import { Eye, KeyRound, Lock, LockOpen, Pencil, PencilLine, Shield, TriangleAlert, UserCheck, UserMinus, UserPlus } from "lucide-react";
import { ActiveAccountsCard } from "../components/ActiveAccountsCard";
import { CardList, type RecordCard } from "../components/CardList";
import { ChangeUserRoleDialog } from "../components/ChangeUserRoleDialog";
import { CreateUserDialog } from "../components/CreateUserDialog";
import { DeactivateUserDialog } from "../components/DeactivateUserDialog";
import { EditUserProfileDialog } from "../components/EditUserProfileDialog";
import { EmptyState } from "../components/EmptyState";
import { EmptyValue } from "../components/ExpiryDate";
import { FilterBox, type FilterSummaryPart } from "../components/FilterBox";
import { ListPager } from "../components/ListPager";
import { MoreActionsMenu } from "../components/MoreActionsMenu";
import { ReactivateUserDialog } from "../components/ReactivateUserDialog";
import { ResetUserPasswordDialog } from "../components/ResetUserPasswordDialog";
import { RuleBlockedButton } from "../components/RuleBlockedButton";
import { SearchField } from "../components/SearchField";
import { StatusPill } from "../components/StatusPill";
import { StatusSwitch } from "../components/StatusSwitch";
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
import { initials } from "../utils/initials";
import { defaultStatusSwitchLabels } from "../utils/statusSwitchLabels";
import { useHeldHeight } from "../utils/useHeldHeight";
import { useNarrowLayout } from "../utils/useNarrowLayout";
import { roleLabels } from "../utils/roleLabels";

/** The LAN edition permits at most this many active accounts; the API enforces it. */
const maxActiveAccounts = 6;

const createLimitExplanation =
  "Novi nalog nije moguće napraviti jer je dostignut najveći dozvoljeni broj aktivnih naloga (6).";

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

  const summary: FilterSummaryPart[] = [
    { text: defaultStatusSwitchLabels[filters.status], counted: filters.status !== defaultFilters.status },
  ];
  if (filters.role !== "") {
    summary.push({ text: roleLabels[filters.role], counted: true });
  }

  return (
    <FilterBox summary={summary} appliedSearch={filters.search} onSubmit={handleSubmit(() => apply({}))}>
      <div className="filter-bar__field filter-bar__status">
        <span className="filter-bar__label" id="user-status-label">Status</span>
        <StatusSwitch
          value={filters.status}
          labelId="user-status-label"
          onChange={(status: UserStatusFilter) => apply({ status })}
        />
      </div>
      <div className="filter-bar__field">
        <label htmlFor="user-role" className="filter-bar__label">Uloga</label>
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
      <div className="filter-bar__field">
        <label htmlFor="user-sort" className="filter-bar__label">Sortiranje</label>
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
      <SearchField
        id="user-search"
        placeholder="Korisničko ime, ime ili prezime"
        registration={register("search")}
      />
    </FilterBox>
  );
}

const roleIcons = { Administrator: Shield, Operator: PencilLine, Viewer: Eye } as const;

function RoleCell({ role }: { role: UserListItem["role"] }) {
  // No role or several roles: the account needs a role change.
  if (role === null) {
    return (
      <span className="role-badge role-badge--invalid">
        <TriangleAlert aria-hidden="true" />
        Neispravna uloga
      </span>
    );
  }
  if (!(role in roleLabels)) {
    return <span className="role-badge">{role}</span>;
  }
  const knownRole = role as UserRoleFilter;
  const Icon = roleIcons[knownRole];
  return (
    <span className={`role-badge role-badge--${knownRole.toLowerCase()}`}>
      <Icon aria-hidden="true" />
      {roleLabels[knownRole]}
    </span>
  );
}

/** The decorative initials take one of a few colours, chosen from the name, as in the mockup. */
const initialsTones = 6;

function UserInitials({ user }: { user: UserListItem }) {
  const tone = (user.firstName.length + user.lastName.length) % initialsTones;
  return (
    <span className={`person__initials person__initials--${tone}`} aria-hidden="true">
      {initials(user.firstName, user.lastName)}
    </span>
  );
}

function PersonCell({ user }: { user: UserListItem }) {
  return (
    <div className="person">
      <UserInitials user={user} />
      <div className="person__text">
        <div className="person__name">{user.firstName} {user.lastName}</div>
        <div className="person__username">{user.username}</div>
      </div>
    </div>
  );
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

function UserFlags({ user }: { user: UserListItem }) {
  if (!user.isLockedOut && !user.mustChangePassword) {
    return null;
  }
  return (
    <div className="row-flags">
      {user.isLockedOut && (
        <span className="row-flag row-flag--locked"><Lock aria-hidden="true" />Zaključan</span>
      )}
      {user.mustChangePassword && (
        <span className="row-flag row-flag--password"><KeyRound aria-hidden="true" />Čeka promenu lozinke</span>
      )}
    </div>
  );
}

/** Email above phone, only the values that exist; a single muted `nije uneto` when both are missing. */
function UserContact({ user }: { user: UserListItem }) {
  return (
    <div className="contact">
      {user.email && <div>{user.email}</div>}
      {user.phoneNumber && <div className="contact__phone">{user.phoneNumber}</div>}
      {!user.email && !user.phoneNumber && <EmptyValue text="nije uneto" />}
    </div>
  );
}

type UserActionHandlers = {
  isOwn: boolean;
  limitReached: boolean;
  onEdit: (id: string) => void;
  onChangeRole: (id: string) => void;
  onDeactivate: (user: UserListItem) => void;
  onReactivate: (user: UserListItem) => void;
  onResetPassword: (user: UserListItem) => void;
  onUnlock: (user: UserListItem) => void;
};

/**
 * The actions of one account, the same on its table row and its card: `Izmeni` and the `Još` menu,
 * which also holds the status action. `idPrefix` keeps the ids of
 * a card's menu and reason bubbles apart from the row's, so a card drawn when the screen narrows
 * never inherits the open menu or bubble of the row it replaces.
 */
function UserActions({
  user,
  idPrefix,
  isOwn,
  limitReached,
  onEdit,
  onChangeRole,
  onDeactivate,
  onReactivate,
  onResetPassword,
  onUnlock,
}: UserActionHandlers & { user: UserListItem; idPrefix: string }) {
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
    <>
      <RuleBlockedButton
        className="secondary"
        blockedReason={user.isActive ? null : inactiveEditExplanation}
        reasonId={`${idPrefix}edit-disabled-${user.id}`}
        ariaLabel={`Izmeni podatke korisnika ${user.username}`}
        onClick={() => onEdit(user.id)}
      >
        <Pencil aria-hidden="true" />
        Izmeni
      </RuleBlockedButton>
      <MoreActionsMenu
        menuId={`${idPrefix}more-actions-${user.id}`}
        items={[
          { label: "Promeni ulogu", icon: Shield, blockedReason: roleExplanation, onSelect: () => onChangeRole(user.id) },
          { label: "Resetuj lozinku", icon: KeyRound, blockedReason: resetExplanation, onSelect: () => onResetPassword(user) },
          { label: "Otključaj", icon: LockOpen, blockedReason: unlockExplanation, onSelect: () => onUnlock(user) },
          // One place for the status action, last in the menu (docs/DESIGN.md, "Row actions in
          // lists"): an active account can be deactivated, a deactivated one reactivated.
          user.isActive
            ? {
                label: "Deaktiviraj",
                icon: UserMinus,
                blockedReason: isOwn ? ownDeactivateExplanation : null,
                onSelect: () => onDeactivate(user),
              }
            : {
                label: "Ponovo aktiviraj",
                icon: UserCheck,
                blockedReason: limitReached ? reactivateLimitExplanation : null,
                onSelect: () => onReactivate(user),
              },
        ]}
      />
    </>
  );
}

function UserRow({ user, ...actions }: UserActionHandlers & { user: UserListItem }) {
  return (
    <tr className={user.isActive ? undefined : "users-table__row--inactive"}>
      <td><PersonCell user={user} /></td>
      <td><RoleCell role={user.role} /></td>
      <td>
        <StatusPill isActive={user.isActive} />
        <UserFlags user={user} />
      </td>
      <td><UserContact user={user} /></td>
      <td className="data-table__actions">
        <UserActions user={user} idPrefix="" {...actions} />
      </td>
    </tr>
  );
}

/** The card of one account in the narrow layout, with the same data and actions as its row. */
function userCard(user: UserListItem, actions: UserActionHandlers): RecordCard {
  return {
    leading: <UserInitials user={user} />,
    heading: <>{user.firstName} {user.lastName}</>,
    subheading: <span className="person__username">{user.username}</span>,
    trailing: <StatusPill isActive={user.isActive} />,
    middle: (
      <>
        <div className="user-card__badges">
          <RoleCell role={user.role} />
          <UserFlags user={user} />
        </div>
        {(user.email || user.phoneNumber) && <UserContact user={user} />}
      </>
    ),
    actions: <UserActions user={user} idPrefix="card-" {...actions} />,
    className: user.isActive ? "user-card" : "user-card user-card--inactive",
  };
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
  const narrow = useNarrowLayout();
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
  // While a new read has no answer yet, the list area keeps its height, so the panel does not
  // shrink and grow again; a failure or the new list releases it.
  const listBody = useHeldHeight<HTMLDivElement>(users.isPending);
  const activeAccountCount = list ? Number(list.activeAccountCount) : 0;
  // The count does not depend on the filters, so while a new filtered list loads the card keeps
  // the last count the server gave (decided by the user on 2026-11-26). A failed read removes the
  // card and forgets the count, so the card returns only with a new list.
  const [lastActiveAccountCount, setLastActiveAccountCount] = useState<number | null>(null);
  if (list && activeAccountCount !== lastActiveAccountCount) {
    setLastActiveAccountCount(activeAccountCount);
  } else if (!list && users.isError && lastActiveAccountCount !== null) {
    setLastActiveAccountCount(null);
  }
  const cardCount = list ? activeAccountCount : users.isPending ? lastActiveAccountCount : null;
  const totalPages = list ? Number(list.totalPages) : 0;
  // The count can exceed the limit (after --recover-admin), so "reached" means at or above it.
  const limitReached = activeAccountCount >= maxActiveAccounts;
  const actionHandlers = (user: UserListItem): UserActionHandlers => ({
    isOwn: user.username === ownUsername,
    limitReached,
    onEdit: setEditingId,
    onChangeRole: setChangingRoleId,
    onDeactivate: setDeactivating,
    onReactivate: setReactivating,
    onResetPassword: setResettingPassword,
    onUnlock: setUnlocking,
  });

  return (
    <main className="private-page users-page">
      <section>
        <div className="page-head">
          <h1>Korisnici</h1>
          {/* Until the list arrives the count is unknown, so the action waits for the server. */}
          <RuleBlockedButton
            disabled={!list}
            blockedReason={list && limitReached ? createLimitExplanation : null}
            reasonId="create-user-disabled"
            tooltipSide="end"
            onClick={() => setCreating(true)}
          >
            <UserPlus aria-hidden="true" />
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
        {cardCount !== null && <ActiveAccountsCard count={cardCount} limit={maxActiveAccounts} />}
        <div className="list-panel">
          <UserFilters filters={filters} onChange={changeFilters} />
          <div className="list-panel__body" ref={listBody}>
            {users.isPending && <p className="list-panel__status">Učitavanje korisnika...</p>}
            {users.isError && <ListFailure error={users.error} />}
            {list && (
              <>
                {list.items.length === 0 ? (
                  <EmptyState text="Nema korisnika za prikaz." />
                ) : narrow ? (
                  <CardList
                    items={list.items}
                    getKey={(user) => user.id}
                    renderCard={(user) => userCard(user, actionHandlers(user))}
                  />
                ) : (
                  <div className="table-scroll">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th scope="col">Korisnik</th>
                          <th scope="col">Uloga</th>
                          <th scope="col">Status</th>
                          <th scope="col">Kontakt</th>
                          <th scope="col" className="data-table__actions">Radnje</th>
                        </tr>
                      </thead>
                      <tbody>
                        {list.items.map((user) => (
                          <UserRow key={user.id} user={user} {...actionHandlers(user)} />
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
                <ListPager
                  page={page}
                  totalPages={totalPages}
                  shownCount={list.items.length}
                  totalCount={Number(list.totalCount)}
                  onPageChange={setPage}
                />
              </>
            )}
          </div>
        </div>
      </section>
    </main>
  );
}
