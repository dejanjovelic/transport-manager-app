import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Pencil, UserPlus } from "lucide-react";
import { CardList, type RecordCard } from "../components/CardList";
import { CreateDriverDialog } from "../components/CreateDriverDialog";
import { DriverNote } from "../components/DriverNote";
import { EditDriverDialog } from "../components/EditDriverDialog";
import { EmptyState } from "../components/EmptyState";
import { EmptyValue } from "../components/ExpiryDate";
import { ListPager } from "../components/ListPager";
import { StatusPill } from "../components/StatusPill";
import { driverQueryKeys, getDrivers, type Driver, type DriverListParams } from "../api/drivers";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import { useAuth } from "../context/AuthContextDefinition";
import { useNarrowLayout } from "../utils/useNarrowLayout";

/**
 * The actions of one driver, the same on its table row and its card. A driver row has no `Još`
 * menu; the administrator's status action comes with vehicles-and-drivers Slice 13.
 */
function DriverActions({ driver, onEdit }: { driver: Driver; onEdit: (driver: Driver) => void }) {
  return (
    <button
      type="button"
      className="secondary"
      aria-label={`Izmeni podatke vozača ${driver.lastName} ${driver.firstName}`}
      onClick={() => onEdit(driver)}
    >
      <Pencil aria-hidden="true" />
      Izmeni
    </button>
  );
}

/** `onEdit` is absent for a role that can never change drivers, so the row has no actions cell. */
function DriverRow({ driver, onEdit }: { driver: Driver; onEdit?: (driver: Driver) => void }) {
  return (
    <tr className={driver.isActive ? undefined : "users-table__row--inactive"}>
      <td>
        {driver.lastName} {driver.firstName}
        <DriverNote driverId={driver.id} name={`${driver.lastName} ${driver.firstName}`} note={driver.note} idPrefix="" />
      </td>
      <td>{driver.phoneNumber ? driver.phoneNumber : <EmptyValue text="nije uneto" />}</td>
      <td><CurrentVehicle driver={driver} /></td>
      <td><StatusPill isActive={driver.isActive} /></td>
      {onEdit && (
        <td className="data-table__actions">
          <DriverActions driver={driver} onEdit={onEdit} />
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
 * The card of one driver in the narrow layout: the name with the note icon right after it, the phone number,
 * the vehicle, and the actions (none for a role that can never change drivers). The state pill comes with vehicles-and-drivers Slice 13.
 */
function driverCard(driver: Driver, onEdit?: (driver: Driver) => void): RecordCard {
  return {
    heading: <>{driver.lastName} {driver.firstName}</>,
    headingAfter: (
      <DriverNote driverId={driver.id} name={`${driver.lastName} ${driver.firstName}`} note={driver.note} idPrefix="card-" />
    ),
    middle: (
      <>
        {driver.phoneNumber && <div className="contact">{driver.phoneNumber}</div>}
        <dl className="record-facts">
          <div><dt>Vozilo</dt><dd><CurrentVehicle driver={driver} /></dd></div>
        </dl>
      </>
    ),
    actions: onEdit ? <DriverActions driver={driver} onEdit={onEdit} /> : undefined,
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
  const narrow = useNarrowLayout();
  // A viewer can never change drivers, so the button is hidden; the API enforces the same rule.
  const role = useAuth().session?.role;
  const canChangeDrivers = role === "Operator" || role === "Administrator";
  const onEdit = canChangeDrivers ? setEditing : undefined;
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
        <div className="list-panel">
          <div className="list-panel__body">
            {drivers.isPending && <p className="list-panel__status">Učitavanje vozača...</p>}
            {drivers.isError && <ListFailure error={drivers.error} />}
            {list && (
              <>
                {list.items.length === 0 ? (
                  <EmptyState text="Nema vozača za prikaz." />
                ) : narrow ? (
                  <CardList items={list.items} getKey={(driver) => String(driver.id)} renderCard={(driver) => driverCard(driver, onEdit)} />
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
                          <DriverRow key={driver.id} driver={driver} onEdit={onEdit} />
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
