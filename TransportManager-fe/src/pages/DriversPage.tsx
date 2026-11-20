import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Pagination } from "../components/Pagination";
import { driverQueryKeys, getDrivers, type Driver, type DriverListParams } from "../api/drivers";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";

function DriverRow({ driver }: { driver: Driver }) {
  return (
    <tr>
      <td>{driver.lastName} {driver.firstName}</td>
      <td>{driver.phoneNumber}</td>
      <td>{driver.isActive ? "Aktivan" : <span className="user-flag user-flag--inactive">Neaktivan</span>}</td>
    </tr>
  );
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
        <p className="eyebrow">TransportManager</p>
        <h1>Vozači</h1>
        {drivers.isPending && <p>Učitavanje vozača...</p>}
        {drivers.isError && <ListFailure error={drivers.error} />}
        {list && list.items.length === 0 && <p>Nema vozača za prikaz.</p>}
        {list && list.items.length > 0 && (
          <div className="table-scroll">
            <table className="users-table">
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
        {list && <Pagination page={page} totalPages={totalPages} onPageChange={setPage} />}
      </section>
    </main>
  );
}
