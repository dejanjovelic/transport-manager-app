import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { CardList, type RecordCard } from "../components/CardList";
import { CreateVehicleDialog } from "../components/CreateVehicleDialog";
import { EmptyState } from "../components/EmptyState";
import { EmptyValue, ExpiryDate } from "../components/ExpiryDate";
import { ListPager } from "../components/ListPager";
import { StatusPill } from "../components/StatusPill";
import { getVehicles, vehicleQueryKeys, type Vehicle, type VehicleListParams } from "../api/vehicles";
import { isConnectivityFailure, isUnauthorized } from "../api/requestFailure";
import { formatConsumptionNorm, formatMileage, vehicleStatusDisplay } from "../utils/vehicleDisplay";
import { useNarrowLayout } from "../utils/useNarrowLayout";
import { useAuth } from "../context/AuthContextDefinition";

const vehicleStateLabels = { active: "Aktivno", inactive: "Neaktivno" };

/** Make on the first line, model below it, smaller and muted. */
function MakeAndModel({ vehicle }: { vehicle: Vehicle }) {
  return (
    <div className="vehicle-name">
      <div className="vehicle-name__make">{vehicle.make}</div>{" "}
      <div className="vehicle-name__model">{vehicle.model}</div>
    </div>
  );
}

/** The operational status as a coloured pill, or a muted `—` for a code the frontend does not know. */
function OperationalStatus({ code }: { code: string }) {
  const status = vehicleStatusDisplay(code);
  if (status === null) {
    return <EmptyValue />;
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

function ConsumptionNorm({ norm }: { norm: number | string | null }) {
  return norm === null ? <EmptyValue /> : <Quantity number={formatConsumptionNorm(norm)} unit="l/100 km" />;
}

/** Row actions and their column come with the vehicle write slices. */
function VehicleRow({ vehicle }: { vehicle: Vehicle }) {
  return (
    <tr className={vehicle.isActive ? undefined : "users-table__row--inactive"}>
      <td className="vehicle-plate">{vehicle.plate}</td>
      <td><MakeAndModel vehicle={vehicle} /></td>
      <td><OperationalStatus code={vehicle.status} /></td>
      <td className="data-table__number"><EstimatedMileage kilometers={vehicle.estimatedMileage} /></td>
      <td className="data-table__number"><ConsumptionNorm norm={vehicle.consumptionNorm} /></td>
      <td>
        <div className="deadlines">
          <ExpiryDate prefix="Reg." date={vehicle.registrationExpiresOn} warning={vehicle.registrationExpiryWarning} />{" "}
          <ExpiryDate prefix="Teh." date={vehicle.nextInspectionOn} warning={vehicle.nextInspectionWarning} />
        </div>
      </td>
      <td><StatusPill isActive={vehicle.isActive} labels={vehicleStateLabels} /></td>
    </tr>
  );
}

/**
 * The card of one vehicle in the narrow layout: the plate as the heading, the other values as
 * labeled lines (so the two dates can be told apart). The state pill comes with
 * vehicles-and-drivers Slice 10, once inactive vehicles can exist; the actions with the write slices.
 */
function vehicleCard(vehicle: Vehicle): RecordCard {
  return {
    heading: vehicle.plate,
    middle: (
      <>
        <MakeAndModel vehicle={vehicle} />
        <dl className="record-facts">
          <div><dt>Status</dt><dd><OperationalStatus code={vehicle.status} /></dd></div>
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
  const [creating, setCreating] = useState(false);
  // A Viewer never changes vehicles, so the button is hidden rather than disabled.
  const role = useAuth().session?.role;
  const canChangeVehicles = role === "Operator" || role === "Administrator";
  const narrow = useNarrowLayout();
  const params: VehicleListParams = { page };
  const vehicles = useQuery({
    queryKey: [...vehicleQueryKeys.list, params],
    queryFn: () => getVehicles(params),
    retry: false,
  });
  const list = vehicles.data;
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
        <div className="list-panel">
          <div className="list-panel__body">
            {vehicles.isPending && <p className="list-panel__status">Učitavanje vozila...</p>}
            {vehicles.isError && <ListFailure error={vehicles.error} />}
            {list && (
              <>
                {list.items.length === 0 ? (
                  <EmptyState text="Nema vozila za prikaz." />
                ) : narrow ? (
                  <CardList items={list.items} getKey={(vehicle) => String(vehicle.id)} renderCard={vehicleCard} />
                ) : (
                  <div className="table-scroll">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th scope="col">Registarska oznaka</th>
                          <th scope="col">Marka i model</th>
                          <th scope="col">Status</th>
                          <th scope="col" className="data-table__number">Kilometraža</th>
                          <th scope="col" className="data-table__number">Normativ potrošnje</th>
                          <th scope="col">Rokovi</th>
                          <th scope="col">Stanje</th>
                        </tr>
                      </thead>
                      <tbody>
                        {list.items.map((vehicle) => (
                          <VehicleRow key={vehicle.id} vehicle={vehicle} />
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
