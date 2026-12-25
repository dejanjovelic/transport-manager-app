import { useState } from "react";
import { useForm } from "react-hook-form";
import { useQuery } from "@tanstack/react-query";
import { Pencil, UserCheck, UserMinus, UserPlus } from "lucide-react";
import { CardList, type RecordCard } from "../components/CardList";
import { CreateDriverDialog } from "../components/CreateDriverDialog";
import { DeactivateDriverDialog } from "../components/DeactivateDriverDialog";
import { DriverNote } from "../components/DriverNote";
import { EditDriverDialog } from "../components/EditDriverDialog";
import { EmptyState } from "../components/EmptyState";
import { EmptyValue } from "../components/ExpiryDate";
import { FilterBox, type FilterSummaryPart } from "../components/FilterBox";
import { ListPager } from "../components/ListPager";
import { ReactivateDriverDialog } from "../components/ReactivateDriverDialog";
import { RecordStateLabel } from "../components/RecordStateLabel";
import { RuleBlockedButton } from "../components/RuleBlockedButton";
import { SearchField } from "../components/SearchField";
import { StatusSwitch } from "../components/StatusSwitch";
import {
  driverQueryKeys,
  getDrivers,
  type Driver,
  type DriverAssignmentFilter,
  type DriverListParams,
  type DriverSort,
  type DriverStatusFilter,
} from "../api/drivers";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import { useAuth } from "../context/AuthContextDefinition";
import { defaultStatusSwitchLabels } from "../utils/statusSwitchLabels";
import { useHeldHeight } from "../utils/useHeldHeight";
import { useNarrowLayout } from "../utils/useNarrowLayout";

const driverStateLabels = { active: "Aktivan", inactive: "Neaktivan" };

const assignmentOptions: { value: DriverAssignmentFilter; label: string }[] = [
  { value: "all", label: "Svi" },
  { value: "assigned", label: "Sa vozilom" },
  { value: "unassigned", label: "Bez vozila" },
];

const sortOptions: { value: DriverSort; label: string }[] = [
  { value: "lastName", label: "Prezime" },
  { value: "firstName", label: "Ime" },
  { value: "vehiclePlate", label: "Registarska oznaka" },
];

type Filters = {
  status: DriverStatusFilter;
  assignment: DriverAssignmentFilter;
  search: string;
  sort: DriverSort;
};

const defaultFilters: Filters = { status: "active", assignment: "all", search: "", sort: "lastName" };

/** Status and sort are always sent; the other filters only when they narrow the list, as on the other lists. */
function toParams(filters: Filters, page: number): DriverListParams {
  const params: DriverListParams = { page, status: filters.status, sort: filters.sort };
  if (filters.assignment !== "all") {
    params.assignment = filters.assignment;
  }
  if (filters.search !== "") {
    params.search = filters.search;
  }
  return params;
}

/**
 * The filter bar of the driver list. Choices apply as soon as they change; the search text applies
 * on `Pretraži` or Enter and with every choice change (docs/DESIGN.md, "Vehicle and driver planning
 * decisions").
 */
function DriverFilters({ filters, onChange }: { filters: Filters; onChange: (filters: Filters) => void }) {
  const { register, handleSubmit, getValues } = useForm<{ search: string }>({ defaultValues: { search: filters.search } });

  // Every change applies the text currently in the search field, so the list always matches
  // what the controls show; typing alone still sends nothing.
  function apply(change: Partial<Filters>) {
    onChange({ ...filters, ...change, search: getValues("search").trim() });
  }

  const summary: FilterSummaryPart[] = [
    { text: defaultStatusSwitchLabels[filters.status], counted: filters.status !== defaultFilters.status },
  ];
  const assignment = assignmentOptions.find((option) => option.value === filters.assignment);
  if (assignment && filters.assignment !== defaultFilters.assignment) {
    summary.push({ text: assignment.label, counted: true });
  }

  return (
    <FilterBox summary={summary} appliedSearch={filters.search} onSubmit={handleSubmit(() => apply({}))}>
      <div className="filter-bar__field filter-bar__status">
        <span className="filter-bar__label" id="driver-status-label">Status</span>
        <StatusSwitch
          value={filters.status}
          labelId="driver-status-label"
          onChange={(status: DriverStatusFilter) => apply({ status })}
        />
      </div>
      <div className="filter-bar__field">
        <label htmlFor="driver-assignment" className="filter-bar__label">Vozilo</label>
        <select
          id="driver-assignment"
          value={filters.assignment}
          onChange={(event) => apply({ assignment: event.target.value as DriverAssignmentFilter })}
        >
          {assignmentOptions.map((option) => (
            <option key={option.value} value={option.value}>{option.label}</option>
          ))}
        </select>
      </div>
      <div className="filter-bar__field">
        <label htmlFor="driver-sort" className="filter-bar__label">Sortiranje</label>
        <select id="driver-sort" value={filters.sort} onChange={(event) => apply({ sort: event.target.value as DriverSort })}>
          {sortOptions.map((option) => (
            <option key={option.value} value={option.value}>{option.label}</option>
          ))}
        </select>
      </div>
      <SearchField id="driver-search" placeholder="Ime, prezime, telefon ili oznaka" registration={register("search")} />
    </FilterBox>
  );
}

/** Why `Izmeni` is blocked on an inactive driver (docs/DESIGN.md, "Vehicle and driver planning decisions"). */
const inactiveDriverExplanation = "Neaktivan vozač se ne može menjati.";

/** What the actions of a driver open; absent for a role that can never change drivers. */
type DriverActionHandlers = {
  onEdit: (driver: Driver) => void;
  /** Absent for a role that can never deactivate (everyone but an administrator). */
  onDeactivate?: (driver: Driver) => void;
  /** Absent for a role that can never reactivate (everyone but an administrator). */
  onReactivate?: (driver: Driver) => void;
};

/**
 * The actions of one driver, the same on its table row and its card: `Izmeni`, blocked with its
 * reason on an inactive driver, and for an administrator the status action as a button (docs/DESIGN.md,
 * "Single row action as a button"). `idPrefix` keeps a card's bubble ids apart from the row's.
 */
function DriverActions({ driver, idPrefix, actions }: { driver: Driver; idPrefix: string; actions: DriverActionHandlers }) {
  const onStatusAction = driver.isActive ? actions.onDeactivate : actions.onReactivate;
  const StatusIcon = driver.isActive ? UserMinus : UserCheck;
  return (
    <>
      <RuleBlockedButton
        className="secondary"
        blockedReason={driver.isActive ? null : inactiveDriverExplanation}
        reasonId={`${idPrefix}driver-edit-disabled-${driver.id}`}
        ariaLabel={`Izmeni podatke vozača ${driver.lastName} ${driver.firstName}`}
        onClick={() => actions.onEdit(driver)}
      >
        <Pencil aria-hidden="true" />
        Izmeni
      </RuleBlockedButton>
      {/* One button for both states, so it keeps focus when the dialog's success changes its label. */}
      {onStatusAction && (
        <button
          type="button"
          className="secondary"
          onClick={(event) => {
            // Safari does not focus a pressed button; the dialog returns focus to what had it.
            event.currentTarget.focus({ preventScroll: true });
            onStatusAction(driver);
          }}
        >
          <StatusIcon aria-hidden="true" />
          {driver.isActive ? "Deaktiviraj" : "Ponovo aktiviraj"}
        </button>
      )}
    </>
  );
}

/** The `Aktivan`/`Neaktivan` state of a driver, with the deactivation bubble on `Neaktivan`. */
function DriverState({ driver, idPrefix }: { driver: Driver; idPrefix: string }) {
  return (
    <RecordStateLabel
      isActive={driver.isActive}
      deactivation={driver.deactivation}
      labels={driverStateLabels}
      reasonId={`${idPrefix}driver-deactivation-${driver.id}`}
    />
  );
}

/** `actions` is absent for a role that can never change drivers, so the row has no actions cell. */
function DriverRow({ driver, actions }: { driver: Driver; actions?: DriverActionHandlers }) {
  return (
    <tr className={driver.isActive ? undefined : "users-table__row--inactive"}>
      <td>
        {driver.lastName} {driver.firstName}
        <DriverNote driverId={driver.id} name={`${driver.lastName} ${driver.firstName}`} note={driver.note} idPrefix="" />
      </td>
      <td>{driver.phoneNumber ? driver.phoneNumber : <EmptyValue text="nije uneto" />}</td>
      <td><CurrentVehicle driver={driver} /></td>
      <td><DriverState driver={driver} idPrefix="" /></td>
      {actions && (
        <td className="data-table__actions">
          <DriverActions driver={driver} idPrefix="" actions={actions} />
        </td>
      )}
    </tr>
  );
}

/** The plate of the vehicle the driver is on, or a muted `Bez vozila`. */
function CurrentVehicle({ driver }: { driver: Driver }) {
  return driver.currentVehicle ? <>{driver.currentVehicle.plate}</> : <EmptyValue text="Bez vozila" />;
}

/**
 * The card of one driver in the narrow layout: the name with the note icon right after it and the
 * state pill at the right, the phone number, the vehicle, and the actions (none for a role that can
 * never change drivers). An inactive driver's card is muted, as an inactive vehicle's is.
 */
function driverCard(driver: Driver, actions?: DriverActionHandlers): RecordCard {
  return {
    heading: <>{driver.lastName} {driver.firstName}</>,
    headingAfter: (
      <DriverNote driverId={driver.id} name={`${driver.lastName} ${driver.firstName}`} note={driver.note} idPrefix="card-" />
    ),
    trailing: <DriverState driver={driver} idPrefix="card-" />,
    middle: (
      <>
        {driver.phoneNumber && <div className="contact">{driver.phoneNumber}</div>}
        <dl className="record-facts">
          <div><dt>Vozilo</dt><dd><CurrentVehicle driver={driver} /></dd></div>
        </dl>
      </>
    ),
    actions: actions ? <DriverActions driver={driver} idPrefix="card-" actions={actions} /> : undefined,
    className: driver.isActive ? undefined : "driver-card--inactive",
  };
}

function ListFailure({ error }: { error: unknown }) {
  // A 401 is a confirmed session loss handled centrally, and a connectivity failure has its
  // own notice with a retry; neither is a list problem.
  if (isUnauthorized(error) || isConnectivityFailure(error)) {
    return null;
  }
  return <p className="alert" role="alert">Lista vozača trenutno nije dostupna.</p>;
}

export function DriversPage() {
  const [page, setPage] = useState(1);
  const [filters, setFilters] = useState(defaultFilters);
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<Driver | null>(null);
  const [deactivating, setDeactivating] = useState<Driver | null>(null);
  const [reactivating, setReactivating] = useState<Driver | null>(null);
  const narrow = useNarrowLayout();
  // A viewer can never change drivers, so the button is hidden; the API enforces the same rule.
  const role = useAuth().session?.role;
  const canChangeDrivers = role === "Operator" || role === "Administrator";
  // Only an administrator deactivates and reactivates; for an operator the button is hidden, not blocked.
  const actions: DriverActionHandlers | undefined = canChangeDrivers
    ? {
        onEdit: setEditing,
        onDeactivate: role === "Administrator" ? setDeactivating : undefined,
        onReactivate: role === "Administrator" ? setReactivating : undefined,
      }
    : undefined;
  const params = toParams(filters, page);
  const drivers = useQuery({
    queryKey: [...driverQueryKeys.list, params],
    queryFn: () => getDrivers(params),
    retry: false,
  });

  function changeFilters(next: Filters) {
    // Any change starts again from the first page of the new result.
    setFilters(next);
    setPage(1);
  }
  const list = drivers.data;
  // While a new read has no answer yet, the list area keeps its height, so the panel does not
  // shrink and grow again; a failure or the new list releases it.
  const listBody = useHeldHeight<HTMLDivElement>(drivers.isPending);
  const totalPages = list ? Number(list.totalPages) : 0;

  return (
    <main className="private-page users-page">
      <section>
        <div className="page-head">
          <h1>Vozači</h1>
          {canChangeDrivers && (
            <button
              type="button"
              onClick={(event) => {
                // Safari does not focus a pressed button; the dialog returns focus to what had it.
                event.currentTarget.focus({ preventScroll: true });
                setCreating(true);
              }}
            >
              <UserPlus aria-hidden="true" />
              Novi vozač
            </button>
          )}
        </div>
        {creating && <CreateDriverDialog onClose={() => setCreating(false)} />}
        {editing !== null && (
          <EditDriverDialog key={editing.id} driver={editing} onClose={() => setEditing(null)} />
        )}
        {deactivating !== null && (
          <DeactivateDriverDialog key={deactivating.id} driver={deactivating} onClose={() => setDeactivating(null)} />
        )}
        {reactivating !== null && (
          <ReactivateDriverDialog key={reactivating.id} driver={reactivating} onClose={() => setReactivating(null)} />
        )}
        <div className="list-panel">
          <DriverFilters filters={filters} onChange={changeFilters} />
          <div className="list-panel__body" ref={listBody}>
            {drivers.isPending && <p className="list-panel__status">Učitavanje vozača...</p>}
            {drivers.isError && <ListFailure error={drivers.error} />}
            {list && (
              <>
                {list.items.length === 0 ? (
                  <EmptyState text="Nema vozača za prikaz." />
                ) : narrow ? (
                  <CardList items={list.items} getKey={(driver) => String(driver.id)} renderCard={(driver) => driverCard(driver, actions)} />
                ) : (
                  <div className="table-scroll">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th scope="col">Prezime i ime</th>
                          <th scope="col">Broj telefona</th>
                          <th scope="col">Vozilo</th>
                          <th scope="col">Status</th>
                          {/* Hidden for a viewer, so the list has no empty column. */}
                          {canChangeDrivers && <th scope="col" className="data-table__actions">Radnje</th>}
                        </tr>
                      </thead>
                      <tbody>
                        {list.items.map((driver) => (
                          <DriverRow key={driver.id} driver={driver} actions={actions} />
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
