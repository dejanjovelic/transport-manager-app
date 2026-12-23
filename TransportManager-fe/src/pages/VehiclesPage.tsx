import { useState } from "react";
import { useForm } from "react-hook-form";
import { useQuery } from "@tanstack/react-query";
import { ArrowRightLeft, CircleCheck, CircleMinus, Pencil, Plus, UserRoundCog } from "lucide-react";
import { AssignVehicleDriverDialog } from "../components/AssignVehicleDriverDialog";
import { CardList, type RecordCard } from "../components/CardList";
import { ChangeVehicleStatusDialog } from "../components/ChangeVehicleStatusDialog";
import { CreateVehicleDialog } from "../components/CreateVehicleDialog";
import { DeactivateVehicleDialog } from "../components/DeactivateVehicleDialog";
import { EditVehicleDialog } from "../components/EditVehicleDialog";
import { EmptyState } from "../components/EmptyState";
import { EmptyValue, ExpiryDate } from "../components/ExpiryDate";
import { ListPager } from "../components/ListPager";
import { MoreActionsMenu, type MoreActionsMenuItem } from "../components/MoreActionsMenu";
import { ReactivateVehicleDialog } from "../components/ReactivateVehicleDialog";
import { RuleBlockedButton } from "../components/RuleBlockedButton";
import { SearchField } from "../components/SearchField";
import { StatusPill } from "../components/StatusPill";
import { StatusSwitch, type StatusSwitchLabels } from "../components/StatusSwitch";
import {
  getVehicles,
  vehicleQueryKeys,
  type Vehicle,
  type VehicleListParams,
  type VehicleOperationalStatusFilter,
  type VehicleSort,
  type VehicleStatusFilter,
} from "../api/vehicles";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import {
  formatConsumptionNorm,
  formatInstantAsLocalDate,
  formatMileage,
  vehicleStatusDisplay,
  vehicleStatusLabels,
} from "../utils/vehicleDisplay";
import { useHeldHeight } from "../utils/useHeldHeight";
import { useReasonBubble } from "../utils/useReasonBubble";
import { useNarrowLayout } from "../utils/useNarrowLayout";
import { useAuth } from "../context/AuthContextDefinition";

const vehicleStateLabels = { active: "Aktivno", inactive: "Neaktivno" };

const statusSwitchLabels: StatusSwitchLabels = { active: "Aktivna", inactive: "Neaktivna", all: "Sva" };

const sortOptions: { value: VehicleSort; label: string }[] = [
  { value: "plate", label: "Registarska oznaka" },
  { value: "makeModel", label: "Marka i model" },
  { value: "estimatedMileage", label: "Kilometraža" },
  { value: "nearestExpiration", label: "Najbliži rok" },
];

type Filters = {
  status: VehicleStatusFilter;
  operationalStatus: VehicleOperationalStatusFilter | "";
  warningsOnly: boolean;
  search: string;
  sort: VehicleSort;
};

const defaultFilters: Filters = { status: "active", operationalStatus: "", warningsOnly: false, search: "", sort: "plate" };

/** Status and sort are always sent; the other filters only when they narrow the list, as on the user list. */
function toParams(filters: Filters, page: number): VehicleListParams {
  const params: VehicleListParams = { page, status: filters.status, sort: filters.sort };
  if (filters.operationalStatus !== "") {
    params.operationalStatus = filters.operationalStatus;
  }
  if (filters.warningsOnly) {
    params.warningsOnly = true;
  }
  if (filters.search !== "") {
    params.search = filters.search;
  }
  return params;
}

/**
 * The filter bar of the vehicle list. Choices apply as soon as they change; the search text applies
 * on `Pretraži` or Enter and with every choice change (docs/DESIGN.md, "Vehicle and driver planning
 * decisions"). The checkbox carries its label to its right, the one exception to labels above the
 * filters (docs/DESIGN.md, "Filter labels").
 */
function VehicleFilters({ filters, onChange }: { filters: Filters; onChange: (filters: Filters) => void }) {
  const { register, handleSubmit, getValues } = useForm<{ search: string }>({ defaultValues: { search: filters.search } });

  // Every change applies the text currently in the search field, so the list always matches
  // what the controls show; typing alone still sends nothing.
  function apply(change: Partial<Filters>) {
    onChange({ ...filters, ...change, search: getValues("search").trim() });
  }

  return (
    <form className="filter-bar" role="search" onSubmit={handleSubmit(() => apply({}))}>
      <div className="filter-bar__field filter-bar__status">
        <span className="filter-bar__label" id="vehicle-status-label">Status</span>
        <StatusSwitch
          value={filters.status}
          labelId="vehicle-status-label"
          labels={statusSwitchLabels}
          onChange={(status: VehicleStatusFilter) => apply({ status })}
        />
      </div>
      <div className="filter-bar__field">
        <label htmlFor="vehicle-operational-status" className="filter-bar__label">Operativni status</label>
        <select
          id="vehicle-operational-status"
          value={filters.operationalStatus}
          onChange={(event) => apply({ operationalStatus: event.target.value as VehicleOperationalStatusFilter | "" })}
        >
          <option value="">Svi statusi</option>
          {(Object.keys(vehicleStatusLabels) as VehicleOperationalStatusFilter[]).map((code) => (
            <option key={code} value={code}>{vehicleStatusLabels[code]}</option>
          ))}
        </select>
      </div>
      <div className="filter-bar__field filter-bar__checkbox">
        <label className="filter-bar__checkbox-label">
          <input
            type="checkbox"
            checked={filters.warningsOnly}
            onChange={(event) => apply({ warningsOnly: event.target.checked })}
          />
          Samo sa upozorenjem
        </label>
      </div>
      <div className="filter-bar__field">
        <label htmlFor="vehicle-sort" className="filter-bar__label">Sortiranje</label>
        <select id="vehicle-sort" value={filters.sort} onChange={(event) => apply({ sort: event.target.value as VehicleSort })}>
          {sortOptions.map((option) => (
            <option key={option.value} value={option.value}>{option.label}</option>
          ))}
        </select>
      </div>
      <SearchField id="vehicle-search" placeholder="Oznaka, marka, model ili vozač" registration={register("search")} />
    </form>
  );
}

/** Why the actions of an inactive vehicle are blocked (docs/DESIGN.md, "Vehicle and driver planning decisions"). */
const inactiveVehicleExplanation = "Neaktivno vozilo se ne može menjati.";

/** The tooltip of the `Neaktivno` label: `Deaktivirao: Petar Jović, 15.11.2026. Razlog: Prodato.` */
function deactivationText(deactivation: NonNullable<Vehicle["deactivation"]>): string {
  return `Deaktivirao: ${deactivation.deactivatedByName}, ${formatInstantAsLocalDate(deactivation.deactivatedAt)} Razlog: ${deactivation.reason}`;
}

/**
 * The `Aktivno`/`Neaktivno` state of a vehicle. `Neaktivno` is a button that opens the stored
 * deactivation in a bubble, with the rules of a blocked button's reason bubble: on mouse hover,
 * keyboard focus, and a tap (docs/DESIGN.md, "Row actions in lists"). `idPrefix` keeps a card's
 * bubble apart from the row's.
 */
function VehicleState({ vehicle, idPrefix }: { vehicle: Vehicle; idPrefix: string }) {
  const deactivation = vehicle.isActive ? null : vehicle.deactivation;
  const bubble = useReasonBubble<HTMLButtonElement>({
    reasonId: `${idPrefix}vehicle-deactivation-${vehicle.id}`,
    enabled: deactivation !== null,
    side: "start",
  });
  if (deactivation === null) {
    return <StatusPill isActive={vehicle.isActive} labels={vehicleStateLabels} />;
  }
  return (
    <span className="blocked-action state-label" {...bubble.wrapperProps}>
      <button
        type="button"
        className="status-pill status-pill--inactive status-pill--button"
        {...bubble.triggerProps}
        onClick={bubble.toggle}
      >
        {vehicleStateLabels.inactive}
      </button>
      <span className="reason-bubble" {...bubble.bubbleProps}>
        {deactivationText(deactivation)}
      </span>
    </span>
  );
}

/** Make on the first line, model below it, smaller and muted. */
function MakeAndModel({ vehicle }: { vehicle: Vehicle }) {
  return (
    <div className="vehicle-name">
      <div className="vehicle-name__make">{vehicle.make}</div>{" "}
      <div className="vehicle-name__model">{vehicle.model}</div>
    </div>
  );
}

/** The operational status as a coloured pill, or a muted `Nepoznat status` for a code the frontend does not know. */
function OperationalStatus({ code }: { code: string }) {
  const status = vehicleStatusDisplay(code);
  if (status === null) {
    return <EmptyValue text="Nepoznat status" />;
  }
  // The pill always shows its active label here; the colour comes from the status, not the state.
  return <StatusPill isActive labels={{ active: status.label, inactive: status.label }} colour={status.colour} />;
}

/** A number in the normal text colour with its unit smaller and muted. */
function Quantity({ number, unit }: { number: string; unit: string }) {
  return (
    <span className="quantity">
      <span className="quantity__number">{number}</span> <span className="quantity__unit">{unit}</span>
    </span>
  );
}

/**
 * The estimated mileage with its muted estimate label: a `procena` line under it in the table, or
 * `(procena)` on the same line in a card.
 */
function EstimatedMileage({ kilometers, inline = false }: { kilometers: number | string; inline?: boolean }) {
  return (
    <>
      <Quantity number={formatMileage(kilometers)} unit="km" />{" "}
      {inline ? <span className="quantity__unit">(procena)</span> : <div className="quantity__note">procena</div>}
    </>
  );
}

/** The current driver as `Prezime Ime`, or a muted `Bez vozača` for a vehicle without one. */
function CurrentDriver({ vehicle }: { vehicle: Vehicle }) {
  const driver = vehicle.currentDriver;
  return driver ? <>{driver.lastName} {driver.firstName}</> : <EmptyValue text="Bez vozača" />;
}

function ConsumptionNorm({ norm }: { norm: number | string | null }) {
  return norm === null ? <EmptyValue text="nije uneto" /> : <Quantity number={formatConsumptionNorm(norm)} unit="l/100 km" />;
}

/** What the actions of a vehicle open; absent for a role that can never change vehicles. */
type VehicleActionHandlers = {
  onEdit: (vehicle: Vehicle) => void;
  onChangeStatus: (vehicle: Vehicle) => void;
  onAssignDriver: (vehicle: Vehicle) => void;
  /** Absent for a role that can never deactivate (everyone but an administrator). */
  onDeactivate?: (vehicle: Vehicle) => void;
  /** Absent for a role that can never reactivate (everyone but an administrator). */
  onReactivate?: (vehicle: Vehicle) => void;
};

/**
 * The actions of one vehicle, the same on its table row and its card: `Izmeni` and the `Još`
 * menu with `Promeni status` and `Dodeli vozača`, and as its last item the administrator's one
 * status action: `Deaktiviraj` on an active vehicle, `Ponovo aktiviraj` on an inactive one.
 * An inactive vehicle keeps `Izmeni` and the two menu items, blocked with their reason. `idPrefix`
 * keeps a card's menu and bubble ids apart from the row's, so a card drawn when the screen narrows
 * never inherits the open menu of the row it replaces.
 */
function VehicleActions({
  vehicle,
  idPrefix,
  actions,
}: {
  vehicle: Vehicle;
  idPrefix: string;
  actions: VehicleActionHandlers;
}) {
  const blockedReason = vehicle.isActive ? null : inactiveVehicleExplanation;
  const items: MoreActionsMenuItem[] = [
    {
      label: "Promeni status",
      icon: ArrowRightLeft,
      blockedReason,
      onSelect: () => actions.onChangeStatus(vehicle),
    },
    {
      label: "Dodeli vozača",
      icon: UserRoundCog,
      blockedReason,
      onSelect: () => actions.onAssignDriver(vehicle),
    },
  ];
  const { onDeactivate, onReactivate } = actions;
  if (onDeactivate && vehicle.isActive) {
    items.push({ label: "Deaktiviraj", icon: CircleMinus, blockedReason: null, onSelect: () => onDeactivate(vehicle) });
  }
  if (onReactivate && !vehicle.isActive) {
    items.push({ label: "Ponovo aktiviraj", icon: CircleCheck, blockedReason: null, onSelect: () => onReactivate(vehicle) });
  }
  return (
    <>
      <RuleBlockedButton
        className="secondary"
        blockedReason={blockedReason}
        reasonId={`${idPrefix}vehicle-edit-disabled-${vehicle.id}`}
        ariaLabel={`Izmeni podatke vozila ${vehicle.plate}`}
        onClick={() => actions.onEdit(vehicle)}
      >
        <Pencil aria-hidden="true" />
        Izmeni
      </RuleBlockedButton>
      <MoreActionsMenu menuId={`${idPrefix}vehicle-more-actions-${vehicle.id}`} items={items} />
    </>
  );
}

/** `actions` is absent for a role that can never change vehicles, so the row has no actions cell. */
function VehicleRow({ vehicle, actions }: { vehicle: Vehicle; actions?: VehicleActionHandlers }) {
  return (
    <tr className={vehicle.isActive ? undefined : "users-table__row--inactive vehicle-row--inactive"}>
      <td className="vehicle-plate">{vehicle.plate}</td>
      <td><MakeAndModel vehicle={vehicle} /></td>
      <td className="vehicle-status"><OperationalStatus code={vehicle.status} /></td>
      <td><CurrentDriver vehicle={vehicle} /></td>
      <td className="data-table__number"><EstimatedMileage kilometers={vehicle.estimatedMileage} /></td>
      <td className="data-table__number"><ConsumptionNorm norm={vehicle.consumptionNorm} /></td>
      <td>
        <div className="deadlines">
          <ExpiryDate prefix="Reg." date={vehicle.registrationExpiresOn} warning={vehicle.registrationExpiryWarning} />{" "}
          <ExpiryDate prefix="Teh." date={vehicle.nextInspectionOn} warning={vehicle.nextInspectionWarning} />
        </div>
      </td>
      <td><VehicleState vehicle={vehicle} idPrefix="" /></td>
      {actions && (
        <td className="data-table__actions">
          <VehicleActions vehicle={vehicle} idPrefix="" actions={actions} />
        </td>
      )}
    </tr>
  );
}

/**
 * The card of one vehicle in the narrow layout: the plate as the heading with the state pill at
 * the right, the other values as labeled lines (so the two dates can be told apart). An inactive
 * vehicle's card is muted. A role that can never change vehicles gets no actions.
 */
function vehicleCard(vehicle: Vehicle, actions?: VehicleActionHandlers): RecordCard {
  return {
    heading: vehicle.plate,
    trailing: <VehicleState vehicle={vehicle} idPrefix="card-" />,
    middle: (
      <>
        <MakeAndModel vehicle={vehicle} />
        <dl className="record-facts">
          <div><dt>Status</dt><dd><OperationalStatus code={vehicle.status} /></dd></div>
          <div><dt>Vozač</dt><dd><CurrentDriver vehicle={vehicle} /></dd></div>
          <div><dt>Kilometraža</dt><dd><EstimatedMileage kilometers={vehicle.estimatedMileage} inline /></dd></div>
          <div><dt>Normativ potrošnje</dt><dd><ConsumptionNorm norm={vehicle.consumptionNorm} /></dd></div>
          <div>
            <dt>Registracija ističe</dt>
            <dd><ExpiryDate date={vehicle.registrationExpiresOn} warning={vehicle.registrationExpiryWarning} /></dd>
          </div>
          <div>
            <dt>Tehnički pregled</dt>
            <dd><ExpiryDate date={vehicle.nextInspectionOn} warning={vehicle.nextInspectionWarning} /></dd>
          </div>
        </dl>
      </>
    ),
    actions: actions ? <VehicleActions vehicle={vehicle} idPrefix="card-" actions={actions} /> : undefined,
    className: vehicle.isActive ? undefined : "vehicle-card--inactive",
  };
}

function ListFailure({ error }: { error: unknown }) {
  // A 401 is a confirmed session loss handled centrally, and a connectivity failure has its
  // own notice with a retry; neither is a list problem.
  if (isUnauthorized(error) || isConnectivityFailure(error)) {
    return null;
  }
  return <p className="alert" role="alert">Lista vozila trenutno nije dostupna.</p>;
}

export function VehiclesPage() {
  const [page, setPage] = useState(1);
  const [filters, setFilters] = useState(defaultFilters);
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<Vehicle | null>(null);
  const [changingStatus, setChangingStatus] = useState<Vehicle | null>(null);
  const [assigningDriver, setAssigningDriver] = useState<Vehicle | null>(null);
  const [deactivating, setDeactivating] = useState<Vehicle | null>(null);
  const [reactivating, setReactivating] = useState<Vehicle | null>(null);
  // A Viewer never changes vehicles, so the buttons and the actions column are hidden rather than disabled.
  const role = useAuth().session?.role;
  const canChangeVehicles = role === "Operator" || role === "Administrator";
  // Only an administrator deactivates and reactivates; for an operator the items are hidden, not blocked.
  const actions: VehicleActionHandlers | undefined = canChangeVehicles
    ? {
        onEdit: setEditing,
        onChangeStatus: setChangingStatus,
        onAssignDriver: setAssigningDriver,
        onDeactivate: role === "Administrator" ? setDeactivating : undefined,
        onReactivate: role === "Administrator" ? setReactivating : undefined,
      }
    : undefined;
  const narrow = useNarrowLayout();
  const params = toParams(filters, page);
  const vehicles = useQuery({
    queryKey: [...vehicleQueryKeys.list, params],
    queryFn: () => getVehicles(params),
    retry: false,
  });

  function changeFilters(next: Filters) {
    // Any change starts again from the first page of the new result.
    setFilters(next);
    setPage(1);
  }
  const list = vehicles.data;
  // While a new read has no answer yet, the list area keeps its height, so the panel does not
  // shrink and grow again; a failure or the new list releases it.
  const listBody = useHeldHeight<HTMLDivElement>(vehicles.isPending);
  const totalPages = list ? Number(list.totalPages) : 0;

  return (
    <main className="private-page users-page">
      <section>
        <div className="page-head">
          <h1>Vozila</h1>
          {canChangeVehicles && (
            <button type="button" onClick={() => setCreating(true)}>
              <Plus aria-hidden="true" />
              Novo vozilo
            </button>
          )}
        </div>
        {creating && <CreateVehicleDialog onClose={() => setCreating(false)} />}
        {editing !== null && (
          <EditVehicleDialog key={editing.id} vehicle={editing} onClose={() => setEditing(null)} />
        )}
        {changingStatus !== null && (
          <ChangeVehicleStatusDialog
            key={changingStatus.id}
            vehicle={changingStatus}
            onClose={() => setChangingStatus(null)}
          />
        )}
        {assigningDriver !== null && (
          <AssignVehicleDriverDialog
            key={assigningDriver.id}
            vehicle={assigningDriver}
            onClose={() => setAssigningDriver(null)}
          />
        )}
        {deactivating !== null && (
          <DeactivateVehicleDialog
            key={deactivating.id}
            vehicle={deactivating}
            onClose={() => setDeactivating(null)}
          />
        )}
        {reactivating !== null && (
          <ReactivateVehicleDialog
            key={reactivating.id}
            vehicle={reactivating}
            onClose={() => setReactivating(null)}
          />
        )}
        <div className="list-panel">
          <VehicleFilters filters={filters} onChange={changeFilters} />
          <div className="list-panel__body" ref={listBody}>
            {vehicles.isPending && <p className="list-panel__status">Učitavanje vozila...</p>}
            {vehicles.isError && <ListFailure error={vehicles.error} />}
            {list && (
              <>
                {list.items.length === 0 ? (
                  <EmptyState text="Nema vozila za prikaz." />
                ) : narrow ? (
                  <CardList items={list.items} getKey={(vehicle) => String(vehicle.id)} renderCard={(vehicle) => vehicleCard(vehicle, actions)} />
                ) : (
                  <div className="table-scroll">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th scope="col" className="data-table__wrapping-heading">Registarska oznaka</th>
                          <th scope="col">Marka i model</th>
                          <th scope="col">Status</th>
                          <th scope="col">Vozač</th>
                          <th scope="col" className="data-table__number">Kilometraža</th>
                          <th scope="col" className="data-table__number data-table__wrapping-heading">Normativ potrošnje</th>
                          <th scope="col">Rokovi</th>
                          <th scope="col">Stanje</th>
                          {canChangeVehicles && <th scope="col" className="data-table__actions">Radnje</th>}
                        </tr>
                      </thead>
                      <tbody>
                        {list.items.map((vehicle) => (
                          <VehicleRow key={vehicle.id} vehicle={vehicle} actions={actions} />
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
