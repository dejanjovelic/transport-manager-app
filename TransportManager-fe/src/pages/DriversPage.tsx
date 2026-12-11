import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { UserPlus } from "lucide-react";
import { CardList, type RecordCard } from "../components/CardList";
import { CreateDriverDialog } from "../components/CreateDriverDialog";
import { EmptyState } from "../components/EmptyState";
import { ListPager } from "../components/ListPager";
import { StatusPill } from "../components/StatusPill";
import { driverQueryKeys, getDrivers, type Driver, type DriverListParams } from "../api/drivers";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import { useAuth } from "../context/AuthContextDefinition";
import { useNarrowLayout } from "../utils/useNarrowLayout";

function DriverRow({ driver }: { driver: Driver }) {
  return (
    <tr className={driver.isActive ? undefined : "users-table__row--inactive"}>
      <td>{driver.lastName} {driver.firstName}</td>
      <td>{driver.phoneNumber}</td>
      <td><StatusPill isActive={driver.isActive} /></td>
    </tr>
  );
}

/**
 * The card of one driver in the narrow layout: the name and the phone number. The state pill
 * (vehicles-and-drivers Slice 13) and the actions (from Slice 03) come later.
 */
function driverCard(driver: Driver): RecordCard {
  return {
    heading: <>{driver.lastName} {driver.firstName}</>,
    middle: driver.phoneNumber ? <div className="contact">{driver.phoneNumber}</div> : undefined,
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
  const narrow = useNarrowLayout();
  // A viewer can never change drivers, so the button is hidden; the API enforces the same rule.
  const role = useAuth().session?.role;
  const canChangeDrivers = role === "Operator" || role === "Administrator";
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
        <div className="list-panel">
          <div className="list-panel__body">
            {drivers.isPending && <p className="list-panel__status">Učitavanje vozača...</p>}
            {drivers.isError && <ListFailure error={drivers.error} />}
            {list && (
              <>
                {list.items.length === 0 ? (
                  <EmptyState text="Nema vozača za prikaz." />
                ) : narrow ? (
                  <CardList items={list.items} getKey={(driver) => String(driver.id)} renderCard={driverCard} />
                ) : (
                  <div className="table-scroll">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th scope="col">Prezime i ime</th>
                          <th scope="col">Broj telefona</th>
                          <th scope="col">Status</th>
                        </tr>
                      </thead>
                      <tbody>
                        {list.items.map((driver) => (
                          <DriverRow key={driver.id} driver={driver} />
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
