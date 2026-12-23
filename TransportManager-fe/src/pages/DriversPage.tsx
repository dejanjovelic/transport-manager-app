import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Pencil, UserMinus, UserPlus } from "lucide-react";
import { CardList, type RecordCard } from "../components/CardList";
import { CreateDriverDialog } from "../components/CreateDriverDialog";
import { DeactivateDriverDialog } from "../components/DeactivateDriverDialog";
import { DriverNote } from "../components/DriverNote";
import { EditDriverDialog } from "../components/EditDriverDialog";
import { EmptyState } from "../components/EmptyState";
import { EmptyValue } from "../components/ExpiryDate";
import { ListPager } from "../components/ListPager";
import { MoreActionsMenu, type MoreActionsMenuItem } from "../components/MoreActionsMenu";
import { RecordStateLabel } from "../components/RecordStateLabel";
import { RuleBlockedButton } from "../components/RuleBlockedButton";
import { driverQueryKeys, getDrivers, type Driver, type DriverListParams } from "../api/drivers";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import { useAuth } from "../context/AuthContextDefinition";
import { useNarrowLayout } from "../utils/useNarrowLayout";

const driverStateLabels = { active: "Aktivan", inactive: "Neaktivan" };

/** Why `Izmeni` is blocked on an inactive driver (docs/DESIGN.md, "Vehicle and driver planning decisions"). */
const inactiveDriverExplanation = "Neaktivan vozač se ne može menjati.";

/** What the actions of a driver open; absent for a role that can never change drivers. */
type DriverActionHandlers = {
  onEdit: (driver: Driver) => void;
  /** Absent for a role that can never deactivate (everyone but an administrator). */
  onDeactivate?: (driver: Driver) => void;
};

/**
 * The actions of one driver, the same on its table row and its card: `Izmeni`, blocked with its
 * reason on an inactive driver, and for an administrator the `Još` menu whose only item is the
 * status action, `Deaktiviraj` on an active driver. A role with no item gets no `Još` button
 * (docs/DESIGN.md, "Row actions in lists"). `idPrefix` keeps a card's menu and bubble ids apart
 * from the row's.
 */
function DriverActions({ driver, idPrefix, actions }: { driver: Driver; idPrefix: string; actions: DriverActionHandlers }) {
  const items: MoreActionsMenuItem[] = [];
  const { onDeactivate } = actions;
  if (onDeactivate && driver.isActive) {
    items.push({ label: "Deaktiviraj", icon: UserMinus, blockedReason: null, onSelect: () => onDeactivate(driver) });
  }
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
      {items.length > 0 && <MoreActionsMenu menuId={`${idPrefix}driver-more-actions-${driver.id}`} items={items} />}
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
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<Driver | null>(null);
  const [deactivating, setDeactivating] = useState<Driver | null>(null);
  const narrow = useNarrowLayout();
  // A viewer can never change drivers, so the button is hidden; the API enforces the same rule.
  const role = useAuth().session?.role;
  const canChangeDrivers = role === "Operator" || role === "Administrator";
  // Only an administrator deactivates; for an operator the item is hidden, not blocked.
  const actions: DriverActionHandlers | undefined = canChangeDrivers
    ? { onEdit: setEditing, onDeactivate: role === "Administrator" ? setDeactivating : undefined }
    : undefined;
  const params: DriverListParams = { page };
  const drivers = useQuery({
    queryKey: [...driverQueryKeys.list, params],
    queryFn: () => getDrivers(params),
    retry: false,
  });
  const list = drivers.data;
  const totalPages = list ? Number(list.totalPages) : 0;

  return (
    <main className="private-page users-page">
      <section>
        <div className="page-head">
          <h1>Vozači</h1>
          {canChangeDrivers && (
            <button type="button" onClick={() => setCreating(true)}>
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
        <div className="list-panel">
          <div className="list-panel__body">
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
